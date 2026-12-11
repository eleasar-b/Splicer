using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;

namespace Splicer;

/// <summary>
/// Loads plug-ins into their own collectible load contexts, gives each one its own
/// Microsoft.Extensions.DependencyInjection container, connects them and unloads them completely
/// again. Thread-safe.
/// </summary>
public sealed class PluginHost : IDisposable
{
    private static readonly string[] s_alwaysShared =
    [
        typeof(IPlugin).Assembly.GetName().Name!,
        typeof(IServiceCollection).Assembly.GetName().Name!,
        typeof(ServiceProvider).Assembly.GetName().Name!,
    ];

    private readonly Lock _gate = new();
    private readonly Dictionary<string, LoadedPlugin> _plugins = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _loadOrder = [];
    private readonly HashSet<string> _shared;
    private readonly DependencyResolver _resolver;
    private readonly PluginServiceBuilder _serviceBuilder;

    /// <summary>Initializes a host without host services. Use <c>AddSplicer</c> to integrate with a host's container.</summary>
    /// <param name="options">Optional options.</param>
    public PluginHost(SplicerOptions? options = null)
        : this(options ?? new SplicerOptions(), hostProvider: null, hostServices: null)
    {
    }

    /// <summary>Initializes a host that exposes host services to plug-ins.</summary>
    /// <param name="options">The options.</param>
    /// <param name="hostProvider">The host's service provider.</param>
    /// <param name="hostServices">The host's registrations.</param>
    internal PluginHost(SplicerOptions options, IServiceProvider? hostProvider, IEnumerable<ServiceDescriptor>? hostServices)
    {
        _shared = new HashSet<string>(s_alwaysShared, StringComparer.OrdinalIgnoreCase);
        _shared.UnionWith(options.SharedAssemblies);
        _shared.UnionWith(options.ExposedHostServices.Select(t => t.Assembly.GetName().Name!));
        _resolver = new DependencyResolver(_shared);
        _serviceBuilder = new PluginServiceBuilder(hostProvider, hostServices, options, _shared);
    }

    /// <summary>Raised after a plug-in has been loaded and started.</summary>
    public event EventHandler<PluginEventArgs>? PluginLoaded;

    /// <summary>Raised before a plug-in is stopped and unloaded. The plug-in is still usable.</summary>
    public event EventHandler<PluginEventArgs>? PluginUnloading;

    /// <summary>
    /// Raised after a plug-in has been unloaded. Its assemblies may still be in memory until the
    /// garbage collector runs; see <see cref="UnloadResult.WaitForCollection"/>.
    /// </summary>
    public event EventHandler<PluginEventArgs>? PluginUnloaded;

    /// <summary>Gets the loaded plug-ins in load order.</summary>
    public IReadOnlyList<PluginDescriptor> Plugins
    {
        get
        {
            lock (_gate)
            {
                return _loadOrder.Select(id => _plugins[id].Descriptor).ToList();
            }
        }
    }

    /// <summary>Checks whether a plug-in is loaded.</summary>
    /// <param name="pluginId">The plug-in id.</param>
    /// <returns>True if the plug-in is loaded.</returns>
    public bool IsLoaded(string pluginId)
    {
        lock (_gate)
        {
            return _plugins.ContainsKey(pluginId);
        }
    }

    /// <summary>
    /// Loads and starts the plug-in in the given folder. Plug-ins whose contracts it references
    /// must already be loaded.
    /// </summary>
    /// <param name="pluginDirectory">The plug-in's folder.</param>
    /// <returns>The loaded plug-in.</returns>
    /// <exception cref="PluginException">The plug-in cannot be loaded.</exception>
    public PluginDescriptor Load(string pluginDirectory)
    {
        var descriptor = PluginDescriptor.Read(pluginDirectory);
        lock (_gate)
        {
            if (_plugins.ContainsKey(descriptor.Id))
            {
                throw new PluginException($"Plug-in '{descriptor.Id}' is already loaded.");
            }

            LoadPlanned(_resolver.Plan(LoadedDescriptors(), [descriptor]));
            return descriptor;
        }
    }

    /// <summary>
    /// Loads all plug-ins from the subfolders of <paramref name="rootDirectory"/> that are not loaded
    /// yet, dependencies first. Subfolders without DLLs are skipped.
    /// </summary>
    /// <param name="rootDirectory">The folder that contains one subfolder per plug-in.</param>
    /// <returns>The newly loaded plug-ins in load order.</returns>
    /// <exception cref="PluginException">A plug-in cannot be loaded.</exception>
    public IReadOnlyList<PluginDescriptor> LoadAll(string rootDirectory)
    {
        var descriptors = Directory.EnumerateDirectories(rootDirectory)
            .Where(dir => Directory.EnumerateFiles(dir, "*.dll").Any())
            .Select(PluginDescriptor.Read)
            .ToList();

        lock (_gate)
        {
            descriptors.RemoveAll(d => _plugins.ContainsKey(d.Id));
            var plan = _resolver.Plan(LoadedDescriptors(), descriptors);
            LoadPlanned(plan);
            return plan.Select(p => p.Plugin).ToList();
        }
    }

    /// <summary>
    /// Unloads a plug-in. All plug-ins that depend on it (directly or indirectly) are stopped and
    /// unloaded first.
    /// </summary>
    /// <param name="pluginId">The plug-in id.</param>
    /// <returns>
    /// The result. Use <see cref="UnloadResult.WaitForCollection"/> to check whether the assemblies
    /// are actually gone from memory.
    /// </returns>
    /// <exception cref="PluginException">The plug-in is not loaded.</exception>
    public UnloadResult Unload(string pluginId)
    {
        lock (_gate)
        {
            if (!_plugins.ContainsKey(pluginId))
            {
                throw new PluginException($"Plug-in '{pluginId}' is not loaded.");
            }

            var order = new List<string>();
            CollectUnloadOrder(pluginId, order);

            var result = new UnloadResult();
            foreach (var id in order)
            {
                UnloadCore(id, result);
            }

            return result;
        }
    }

    /// <summary>
    /// Gets a service registered by a plug-in, for use by the host. Only useful for service types
    /// from shared assemblies. As long as the host holds the instance, the plug-in cannot be collected.
    /// </summary>
    /// <typeparam name="TService">The service type.</typeparam>
    /// <returns>The service of the most recently loaded plug-in that registered it, or null.</returns>
    public TService? GetService<TService>()
        where TService : class
    {
        lock (_gate)
        {
            for (var i = _loadOrder.Count - 1; i >= 0; i--)
            {
                var plugin = _plugins[_loadOrder[i]];
                if (plugin.OwnServiceTypes.Contains(typeof(TService)))
                {
                    return plugin.Services.GetService<TService>();
                }
            }

            return null;
        }
    }

    /// <summary>Gets all implementations of a service type across all loaded plug-ins, in load order.</summary>
    /// <typeparam name="TService">The service type.</typeparam>
    /// <returns>The implementations.</returns>
    public IReadOnlyList<TService> GetServices<TService>()
        where TService : class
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

    /// <summary>Unloads all plug-ins.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            while (_loadOrder.Count > 0)
            {
                Unload(_loadOrder[0]);
            }
        }
    }

    private List<PluginDescriptor> LoadedDescriptors() => _plugins.Values.Select(p => p.Descriptor).ToList();

    private void LoadPlanned(IReadOnlyList<PlannedLoad> plan)
    {
        foreach (var step in plan)
        {
            var dependencies = step.DependencyIds.Select(id => _plugins[id]).ToList();
            LoadCore(step.Plugin, dependencies);
            PluginLoaded?.Invoke(this, new PluginEventArgs(step.Plugin));
        }
    }

    // NoInlining: locals holding plug-in types must not end up in the caller's stack frame,
    // otherwise they keep the load context alive.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void LoadCore(PluginDescriptor descriptor, List<LoadedPlugin> dependencies)
    {
        var context = new PluginLoadContext(descriptor, _shared, dependencies.Select(d => d.Context).ToList());
        ServiceProvider? provider = null;
        try
        {
            var instance = PluginActivator.CreateEntryPoint(context.LoadMainAssembly());
            provider = _serviceBuilder.Build(descriptor, instance, dependencies, out var ownDescriptors);

            _plugins[descriptor.Id] = new LoadedPlugin(descriptor, dependencies, context, instance, provider, ownDescriptors);
            _loadOrder.Add(descriptor.Id);
            instance.OnStarted(provider);
        }
        catch (Exception ex)
        {
            _plugins.Remove(descriptor.Id);
            _loadOrder.Remove(descriptor.Id);
            provider?.Dispose();
            context.Unload();
            throw ex as PluginException
                ?? new PluginException($"Plug-in '{descriptor.Id}' could not be loaded: {ex.Message}", ex);
        }
    }

    /// <summary>Dependents first, the requested plug-in last.</summary>
    private void CollectUnloadOrder(string id, List<string> order)
    {
        if (order.Contains(id, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        foreach (var plugin in _plugins.Values)
        {
            if (plugin.Dependencies.Any(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase)))
            {
                CollectUnloadOrder(plugin.Id, order);
            }
        }

        order.Add(id);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void UnloadCore(string id, UnloadResult result)
    {
        var plugin = _plugins[id];
        PluginUnloading?.Invoke(this, new PluginEventArgs(plugin.Descriptor));

        _plugins.Remove(id);
        _loadOrder.Remove(id);

        try
        {
            plugin.Instance.OnStopping();
        }
        catch (Exception ex)
        {
            result.AddStopError(id, ex);
        }

        try
        {
            plugin.Services.Dispose();
        }
        catch (Exception ex)
        {
            result.AddStopError(id, ex);
        }

        plugin.Context.Unload();
        result.Add(id, new WeakReference(plugin.Context, trackResurrection: false));
        PluginUnloaded?.Invoke(this, new PluginEventArgs(plugin.Descriptor));
    }
}
