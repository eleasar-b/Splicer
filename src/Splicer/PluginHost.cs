using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;

namespace Splicer;

/// <summary>
/// Loads plug-ins into their own collectible load contexts, gives each one its own
/// Microsoft.Extensions.DependencyInjection container, connects them and unloads them
/// completely again. Thread-safe.
/// </summary>
public sealed class PluginHost : IDisposable
{
    /// <summary>Assemblies that are always shared between host and plug-ins.</summary>
    private static readonly string[] s_alwaysShared =
    [
        typeof(IPlugin).Assembly.GetName().Name!,
        typeof(IServiceCollection).Assembly.GetName().Name!,   // M.E.DependencyInjection.Abstractions
        typeof(ServiceProvider).Assembly.GetName().Name!,      // M.E.DependencyInjection
    ];

    private readonly object _gate = new();
    private readonly Dictionary<string, LoadedPlugin> _plugins = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _loadOrder = [];
    private readonly HashSet<string> _shared;
    private readonly IServiceProvider? _hostProvider;
    private readonly IReadOnlyList<ServiceDescriptor> _hostDescriptors;

    /// <summary>Creates a host without host services.</summary>
    public PluginHost(SplicerOptions? options = null)
        : this(options ?? new SplicerOptions(), hostProvider: null, hostServices: null)
    {
    }

    /// <param name="options">Splicer options.</param>
    /// <param name="hostProvider">The host's service provider. Plug-ins can inject its services.</param>
    /// <param name="hostServices">
    /// The host's registrations. Splicer needs them to know which host services to make visible
    /// to plug-ins, because an <see cref="IServiceProvider"/> cannot be enumerated.
    /// </param>
    internal PluginHost(SplicerOptions options, IServiceProvider? hostProvider, IEnumerable<ServiceDescriptor>? hostServices)
    {
        _shared = new HashSet<string>(s_alwaysShared, StringComparer.OrdinalIgnoreCase);
        _shared.UnionWith(options.SharedAssemblies);
        _hostProvider = hostProvider;
        _hostDescriptors = hostProvider is null || hostServices is null
            ? []
            : hostServices.Where(d => IsExposedHostService(d, options)).ToList();
    }

    public IReadOnlyCollection<string> LoadedPlugins
    {
        get { lock (_gate) return [.. _loadOrder]; }
    }

    public bool IsLoaded(string pluginId)
    {
        lock (_gate) return _plugins.ContainsKey(pluginId);
    }

    /// <summary>Loads and starts the plug-in in the given folder. Its dependencies must already be loaded.</summary>
    /// <returns>The plug-in's id.</returns>
    public string Load(string pluginDirectory)
    {
        var manifest = PluginManifest.Read(pluginDirectory);
        lock (_gate)
        {
            LoadCore(manifest);
            return manifest.Id;
        }
    }

    /// <summary>
    /// Loads all plug-ins from the subfolders of <paramref name="rootDirectory"/> in an order that
    /// satisfies their dependencies.
    /// </summary>
    public IReadOnlyList<string> LoadAll(string rootDirectory)
    {
        var manifests = Directory.EnumerateDirectories(rootDirectory)
            .Where(d => File.Exists(Path.Combine(d, PluginManifest.FileName)))
            .Select(PluginManifest.Read)
            .ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);

        var order = new List<PluginManifest>();
        var state = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase); // false = visiting, true = done

        void Visit(PluginManifest m)
        {
            if (state.TryGetValue(m.Id, out var done))
            {
                if (!done) throw new PluginException($"Circular dependency at '{m.Id}'.");
                return;
            }
            state[m.Id] = false;
            foreach (var dep in m.DependsOn)
                if (manifests.TryGetValue(dep, out var depManifest))
                    Visit(depManifest);
            state[m.Id] = true;
            order.Add(m);
        }

        foreach (var m in manifests.Values)
            Visit(m);

        lock (_gate)
        {
            var loaded = new List<string>();
            foreach (var m in order)
            {
                if (_plugins.ContainsKey(m.Id)) continue;
                LoadCore(m);
                loaded.Add(m.Id);
            }
            return loaded;
        }
    }

    /// <summary>
    /// Unloads a plug-in. All plug-ins that depend on it (directly or indirectly) are stopped and
    /// unloaded first. Use <see cref="UnloadResult.WaitForCollection"/> to check whether the
    /// assemblies are actually gone from memory.
    /// </summary>
    public UnloadResult Unload(string pluginId)
    {
        lock (_gate)
        {
            if (!_plugins.ContainsKey(pluginId))
                throw new PluginException($"Plug-in '{pluginId}' is not loaded.");

            var order = new List<string>();
            CollectUnloadOrder(pluginId, order);

            var result = new UnloadResult();
            foreach (var id in order)
                UnloadCore(id, result);
            return result;
        }
    }

    /// <summary>
    /// Gets a service that a plug-in registered, for use by the host. Only makes sense for service
    /// types the host can see, i.e. types from shared assemblies. Returns the service of the most
    /// recently loaded plug-in that registered it.
    /// </summary>
    /// <remarks>
    /// As long as the host holds on to the returned instance, the providing plug-in cannot be
    /// collected from memory.
    /// </remarks>
    public TService? GetService<TService>() where TService : class
    {
        lock (_gate)
        {
            for (var i = _loadOrder.Count - 1; i >= 0; i--)
            {
                var plugin = _plugins[_loadOrder[i]];
                if (plugin.OwnServiceTypes.Contains(typeof(TService)))
                    return plugin.Services.GetService<TService>();
            }
            return null;
        }
    }

    /// <summary>Gets all implementations of a service type across all loaded plug-ins, in load order.</summary>
    public IReadOnlyList<TService> GetServices<TService>() where TService : class
    {
        lock (_gate)
        {
            return _loadOrder
                .Select(id => _plugins[id])
                .Where(p => p.OwnServiceTypes.Contains(typeof(TService)))
                .SelectMany(p => p.Services.GetServices<TService>())
                .ToList();
        }
    }

    /// <summary>Dependents first, the requested plug-in last.</summary>
    private void CollectUnloadOrder(string id, List<string> order)
    {
        if (order.Contains(id, StringComparer.OrdinalIgnoreCase)) return;
        foreach (var p in _plugins.Values)
            if (p.Manifest.DependsOn.Contains(id, StringComparer.OrdinalIgnoreCase))
                CollectUnloadOrder(p.Manifest.Id, order);
        order.Add(id);
    }

    // NoInlining: locals holding plug-in types must not end up in the caller's stack frame,
    // otherwise they keep the load context alive.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void LoadCore(PluginManifest manifest)
    {
        if (_plugins.ContainsKey(manifest.Id))
            throw new PluginException($"Plug-in '{manifest.Id}' is already loaded.");

        var deps = new List<LoadedPlugin>();
        foreach (var depId in manifest.DependsOn)
        {
            if (!_plugins.TryGetValue(depId, out var dep))
                throw new PluginException($"Plug-in '{manifest.Id}' requires '{depId}', which is not loaded.");
            deps.Add(dep);
        }

        var context = new PluginLoadContext(manifest, _shared, deps.Select(d => d.Context).ToList());
        ServiceProvider? provider = null;
        try
        {
            var assembly = context.LoadMainAssembly();
            var entryType = FindEntryType(assembly, manifest);
            var instance = (IPlugin)Activator.CreateInstance(entryType)!;

            var services = new ServiceCollection();
            AddHostServices(services);
            foreach (var dep in CollectTransitive(deps))
                AddExportedServices(services, dep);
            services.AddSingleton(new PluginInfo(manifest.Id, manifest.Directory));

            var firstOwn = services.Count;
            instance.ConfigureServices(services);
            var ownServiceTypes = services.Skip(firstOwn).Select(d => d.ServiceType).ToHashSet();

            provider = services.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateOnBuild = true,
                ValidateScopes = true,
            });

            var plugin = new LoadedPlugin(manifest, deps, context, instance, provider, services.Skip(firstOwn).ToList(), ownServiceTypes);
            _plugins[manifest.Id] = plugin;
            _loadOrder.Add(manifest.Id);
            instance.Start(provider);
        }
        catch (Exception ex)
        {
            _plugins.Remove(manifest.Id);
            _loadOrder.Remove(manifest.Id);
            provider?.Dispose();
            context.Unload();
            throw ex as PluginException ?? new PluginException($"Plug-in '{manifest.Id}' could not be loaded: {ex.Message}", ex);
        }
    }

    private static IEnumerable<LoadedPlugin> CollectTransitive(IEnumerable<LoadedPlugin> direct)
    {
        var seen = new HashSet<LoadedPlugin>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<LoadedPlugin>(direct);
        while (stack.TryPop(out var p))
        {
            if (!seen.Add(p)) continue;
            yield return p;
            foreach (var dep in p.Dependencies)
                stack.Push(dep);
        }
    }

    /// <summary>
    /// Makes host services resolvable in a plug-in's container. Only services the options expose
    /// are forwarded (see <see cref="SplicerOptions"/>).
    /// </summary>
    private void AddHostServices(IServiceCollection services)
    {
        if (_hostProvider is null) return;
        foreach (var group in _hostDescriptors.GroupBy(d => d.ServiceType))
            AddForwarders(services, group.Key, group.ToList(), _hostProvider);
    }

    /// <summary>
    /// Makes a dependency's services visible if their service type lives in an assembly the
    /// dependency exports. Calls go straight to the dependency's instances; no proxies, no RPC.
    /// </summary>
    private static void AddExportedServices(IServiceCollection services, LoadedPlugin dependency)
    {
        var exports = dependency.Manifest.Exports;
        foreach (var group in dependency.OwnDescriptors
                     .Where(IsForwardable)
                     .Where(d => exports.Contains(d.ServiceType.Assembly.GetName().Name!, StringComparer.OrdinalIgnoreCase))
                     .GroupBy(d => d.ServiceType))
            AddForwarders(services, group.Key, group.ToList(), dependency.Services);
    }

    /// <summary>
    /// Adds one registration per source registration, so that both <c>T</c> and
    /// <c>IEnumerable&lt;T&gt;</c> resolve exactly the source's instances.
    /// </summary>
    /// <remarks>
    /// Singletons are forwarded as instances (resolved now). Microsoft DI never disposes instances
    /// it was handed, so unloading a plug-in cannot dispose a singleton that still belongs to the
    /// host or to a dependency. Transients are forwarded through a factory; the consumer's container
    /// then also disposes them, which is fine because Dispose must be idempotent.
    /// </remarks>
    private static void AddForwarders(IServiceCollection services, Type serviceType, IReadOnlyList<ServiceDescriptor> sources, IServiceProvider source)
    {
        for (var i = 0; i < sources.Count; i++)
        {
            var index = i;
            object Resolve() => sources.Count == 1
                ? source.GetRequiredService(serviceType)
                : source.GetServices(serviceType).ElementAt(index)!;

            if (sources[i].Lifetime == ServiceLifetime.Singleton)
                services.AddSingleton(serviceType, Resolve());
            else
                services.AddTransient(serviceType, _ => Resolve());
        }
    }

    /// <summary>
    /// Open generics (e.g. ILogger&lt;T&gt;), keyed and scoped services cannot be forwarded yet.
    /// </summary>
    private static bool IsForwardable(ServiceDescriptor d)
        => !d.ServiceType.ContainsGenericParameters
           && !d.IsKeyedService
           && d.Lifetime != ServiceLifetime.Scoped;

    private bool IsExposedHostService(ServiceDescriptor d, SplicerOptions options)
        => IsForwardable(d)
           && d.ServiceType != typeof(PluginHost)
           && (options.ExposedHostServices.Contains(d.ServiceType)
               || _shared.Contains(d.ServiceType.Assembly.GetName().Name!));

    private static Type FindEntryType(Assembly assembly, PluginManifest manifest)
    {
        var candidates = assembly.GetExportedTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IPlugin).IsAssignableFrom(t))
            .ToList();
        return candidates.Count switch
        {
            1 => candidates[0],
            0 => throw new PluginException($"'{manifest.Assembly}' contains no public IPlugin implementation."),
            _ => throw new PluginException($"'{manifest.Assembly}' contains more than one IPlugin implementation."),
        };
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void UnloadCore(string id, UnloadResult result)
    {
        var plugin = _plugins[id];
        _plugins.Remove(id);
        _loadOrder.Remove(id);

        try { plugin.Instance.Stop(); }
        catch (Exception ex) { result.AddStopError(id, ex); }

        try { plugin.Services.Dispose(); }
        catch (Exception ex) { result.AddStopError(id, ex); }

        plugin.Context.Unload();
        result.Add(id, new WeakReference(plugin.Context, trackResurrection: false));
    }

    public void Dispose()
    {
        lock (_gate)
        {
            while (_loadOrder.Count > 0)
                Unload(_loadOrder[0]);
        }
    }

    private sealed record LoadedPlugin(
        PluginManifest Manifest,
        IReadOnlyList<LoadedPlugin> Dependencies,
        PluginLoadContext Context,
        IPlugin Instance,
        ServiceProvider Services,
        IReadOnlyList<ServiceDescriptor> OwnDescriptors,
        IReadOnlySet<Type> OwnServiceTypes);
}
