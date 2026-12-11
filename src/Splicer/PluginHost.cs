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

    /// <summary>
    /// Loads and starts the plug-in in the given folder. Plug-ins whose contracts it references
    /// must already be loaded.
    /// </summary>
    /// <returns>The plug-in's id.</returns>
    public string Load(string pluginDirectory)
    {
        var descriptor = PluginDescriptor.Read(pluginDirectory);
        lock (_gate)
        {
            var exporters = LoadedExporters();
            AddExports(exporters, descriptor);
            var deps = FindDependencies(descriptor, exporters).Select(d => _plugins[d.Id]).ToList();
            LoadCore(descriptor, deps);
            return descriptor.Id;
        }
    }

    /// <summary>
    /// Loads all plug-ins from the subfolders of <paramref name="rootDirectory"/>, in an order that
    /// satisfies their dependencies. Subfolders without a plug-in are skipped.
    /// </summary>
    public IReadOnlyList<string> LoadAll(string rootDirectory)
    {
        var descriptors = new List<PluginDescriptor>();
        foreach (var dir in Directory.EnumerateDirectories(rootDirectory))
        {
            if (!Directory.EnumerateFiles(dir, "*.dll").Any()) continue;
            descriptors.Add(PluginDescriptor.Read(dir));
        }

        lock (_gate)
        {
            descriptors.RemoveAll(d => _plugins.ContainsKey(d.Id));
            var duplicate = descriptors.GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
            if (duplicate is not null)
                throw new PluginException($"Several folders contain the plug-in '{duplicate.Key}'.");

            var exporters = LoadedExporters();
            foreach (var d in descriptors)
                AddExports(exporters, d);

            var dependencies = descriptors.ToDictionary(d => d.Id, d => FindDependencies(d, exporters), StringComparer.OrdinalIgnoreCase);

            // Topological order: dependencies first.
            var order = new List<PluginDescriptor>();
            var state = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase); // false = visiting, true = done
            void Visit(PluginDescriptor d)
            {
                if (_plugins.ContainsKey(d.Id)) return;
                if (state.TryGetValue(d.Id, out var done))
                {
                    if (!done) throw new PluginException($"Circular dependency at '{d.Id}'.");
                    return;
                }
                state[d.Id] = false;
                foreach (var dep in dependencies[d.Id])
                    Visit(dep);
                state[d.Id] = true;
                order.Add(d);
            }
            foreach (var d in descriptors)
                Visit(d);

            foreach (var d in order)
                LoadCore(d, dependencies[d.Id].Select(dep => _plugins[dep.Id]).ToList());
            return order.Select(d => d.Id).ToList();
        }
    }

    /// <summary>Contract assembly name → the loaded plug-in that exports it.</summary>
    private Dictionary<string, PluginDescriptor> LoadedExporters()
    {
        var exporters = new Dictionary<string, PluginDescriptor>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in _plugins.Values)
            foreach (var contract in p.Descriptor.Exports)
                exporters[contract] = p.Descriptor;
        return exporters;
    }

    private static void AddExports(Dictionary<string, PluginDescriptor> exporters, PluginDescriptor descriptor)
    {
        foreach (var contract in descriptor.Exports)
        {
            if (exporters.TryGetValue(contract, out var other) && !string.Equals(other.Id, descriptor.Id, StringComparison.OrdinalIgnoreCase))
                throw new PluginException(
                    $"Both '{other.Id}' and '{descriptor.Id}' ship the contract assembly '{contract}'. " +
                    "Only the providing plug-in may ship it; consumers should reference it with Private=\"false\".");
            exporters[contract] = descriptor;
        }
    }

    /// <summary>
    /// The plug-ins whose contracts <paramref name="descriptor"/> references. A referenced assembly
    /// that no plug-in exports must be resolvable by the host, otherwise loading would fail later.
    /// </summary>
    private List<PluginDescriptor> FindDependencies(PluginDescriptor descriptor, Dictionary<string, PluginDescriptor> exporters)
    {
        var deps = new List<PluginDescriptor>();
        foreach (var reference in descriptor.References)
        {
            if (exporters.TryGetValue(reference, out var exporter))
            {
                if (!string.Equals(exporter.Id, descriptor.Id, StringComparison.OrdinalIgnoreCase) && !deps.Contains(exporter))
                    deps.Add(exporter);
            }
            else if (!IsHostAssembly(reference))
            {
                throw new PluginException(
                    $"Plug-in '{descriptor.Id}' references '{reference}', but neither a loaded plug-in nor the host provides it.");
            }
        }
        return deps;
    }

    private static readonly Lazy<HashSet<string>> s_trustedPlatformAssemblies = new(() =>
        ((AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string) ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(Path.GetFileNameWithoutExtension)
            .OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase));

    /// <summary>True if the default load context can provide the assembly (framework, host, shared).</summary>
    private bool IsHostAssembly(string name)
        => _shared.Contains(name)
           || s_trustedPlatformAssemblies.Value.Contains(name)
           || System.Runtime.Loader.AssemblyLoadContext.Default.Assemblies.Any(a => string.Equals(a.GetName().Name, name, StringComparison.OrdinalIgnoreCase));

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
            if (p.Dependencies.Any(d => string.Equals(d.Descriptor.Id, id, StringComparison.OrdinalIgnoreCase)))
                CollectUnloadOrder(p.Descriptor.Id, order);
        order.Add(id);
    }

    // NoInlining: locals holding plug-in types must not end up in the caller's stack frame,
    // otherwise they keep the load context alive.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void LoadCore(PluginDescriptor descriptor, List<LoadedPlugin> deps)
    {
        if (_plugins.ContainsKey(descriptor.Id))
            throw new PluginException($"Plug-in '{descriptor.Id}' is already loaded.");

        var context = new PluginLoadContext(descriptor, _shared, deps.Select(d => d.Context).ToList());
        ServiceProvider? provider = null;
        try
        {
            var assembly = context.LoadMainAssembly();
            var entryType = FindEntryType(assembly, descriptor);
            var instance = (IPlugin)Activator.CreateInstance(entryType)!;

            var services = new ServiceCollection();
            AddHostServices(services);
            foreach (var dep in CollectTransitive(deps))
                AddExportedServices(services, dep);
            services.AddSingleton(new PluginInfo(descriptor.Id, descriptor.Directory));

            var firstOwn = services.Count;
            instance.ConfigureServices(services);
            var ownServiceTypes = services.Skip(firstOwn).Select(d => d.ServiceType).ToHashSet();

            provider = services.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateOnBuild = true,
                ValidateScopes = true,
            });

            var plugin = new LoadedPlugin(descriptor, deps, context, instance, provider, services.Skip(firstOwn).ToList(), ownServiceTypes);
            _plugins[descriptor.Id] = plugin;
            _loadOrder.Add(descriptor.Id);
            instance.Start(provider);
        }
        catch (Exception ex)
        {
            _plugins.Remove(descriptor.Id);
            _loadOrder.Remove(descriptor.Id);
            provider?.Dispose();
            context.Unload();
            throw ex as PluginException ?? new PluginException($"Plug-in '{descriptor.Id}' could not be loaded: {ex.Message}", ex);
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
        var exports = dependency.Descriptor.Exports;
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

    private static Type FindEntryType(Assembly assembly, PluginDescriptor descriptor)
    {
        var candidates = assembly.GetExportedTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IPlugin).IsAssignableFrom(t))
            .ToList();
        return candidates.Count switch
        {
            1 => candidates[0],
            0 => throw new PluginException($"'{Path.GetFileName(descriptor.AssemblyPath)}' contains no public IPlugin implementation."),
            _ => throw new PluginException($"'{Path.GetFileName(descriptor.AssemblyPath)}' contains more than one IPlugin implementation."),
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
        PluginDescriptor Descriptor,
        IReadOnlyList<LoadedPlugin> Dependencies,
        PluginLoadContext Context,
        IPlugin Instance,
        ServiceProvider Services,
        IReadOnlyList<ServiceDescriptor> OwnDescriptors,
        IReadOnlySet<Type> OwnServiceTypes);
}
