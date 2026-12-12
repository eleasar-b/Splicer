using System.Diagnostics;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Splicer.Diagnostics;

namespace Splicer;

/// <summary>
/// Loads plug-ins into their own collectible load contexts, gives each one its own
/// Microsoft.Extensions.DependencyInjection container, connects them and unloads them completely
/// again. Thread-safe.
/// </summary>
public sealed class PluginHost : IDisposable
{
    private readonly Lock _gate = new();
    private readonly PluginTable _plugins = new();
    private readonly HashSet<string> _shared;
    private readonly DependencyResolver _resolver;
    private readonly PluginLifecycle _lifecycle;
    private readonly ExtensionRegistry _extensions;
    private readonly LeakDetector _leakDetector;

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
        _shared = options.AllSharedAssemblies();
        _resolver = new DependencyResolver(_shared);
        _extensions = new ExtensionRegistry(ResolveAll);
        _lifecycle = new PluginLifecycle(_shared, new PluginServiceBuilder(hostProvider, hostServices, options, _shared, _extensions));
        _leakDetector = new LeakDetector(_shared, hostProvider, LivePlugins, this, _extensions);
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
                return _plugins.Descriptors();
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
            return _plugins.Contains(pluginId);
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
            if (_plugins.Contains(descriptor.Id))
            {
                throw new PluginException($"Plug-in '{descriptor.Id}' is already loaded.");
            }

            LoadPlanned(_resolver.Plan(_plugins.Descriptors(), [descriptor]));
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
            descriptors.RemoveAll(d => _plugins.Contains(d.Id));
            var plan = _resolver.Plan(_plugins.Descriptors(), descriptors);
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
    /// are actually gone from memory, and <see cref="UnloadResult.DiagnoseLeaks"/> to find out why not.
    /// </returns>
    /// <exception cref="PluginException">The plug-in is not loaded.</exception>
    public UnloadResult Unload(string pluginId)
    {
        lock (_gate)
        {
            EnsureLoaded(pluginId);
            return UnloadAll(_plugins.UnloadOrder(pluginId));
        }
    }

    /// <summary>
    /// Reloads a plug-in and everything that depends on it from their folders, e.g. after its DLL
    /// was replaced. The new files are read and checked before anything is unloaded, so a broken or
    /// incompatible file leaves the running version in place.
    /// </summary>
    /// <param name="pluginId">The plug-in id.</param>
    /// <returns>The old generation's unload result and the newly loaded plug-ins.</returns>
    /// <exception cref="PluginException">
    /// The plug-in is not loaded, the new files cannot be loaded, or a plug-in failed to start
    /// (in that case it and its dependents stay unloaded).
    /// </exception>
    public ReloadResult Reload(string pluginId)
    {
        lock (_gate)
        {
            EnsureLoaded(pluginId);
            var order = _plugins.UnloadOrder(pluginId);
            var fresh = order.Select(id => PluginDescriptor.Read(_plugins[id].Descriptor.Directory)).ToList();
            var remaining = _plugins.Descriptors().Where(d => !order.Contains(d.Id, StringComparer.OrdinalIgnoreCase));
            var plan = _resolver.Plan(remaining, fresh);

            var unloaded = UnloadAll(order);
            LoadPlanned(plan);
            return new ReloadResult(unloaded, plan.Select(p => p.Plugin).ToList());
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
            return _plugins.Owners(typeof(TService)).LastOrDefault()?.Services.GetService<TService>();
        }
    }

    /// <summary>
    /// Gets a loaded plug-in's own service provider, for integrations that work per plug-in (such as
    /// <c>EByte.Splicer.AspNetCore</c>). Drop every reference to it, and to the services it created,
    /// when the plug-in is unloaded (<see cref="PluginUnloading"/>); otherwise the plug-in stays in memory.
    /// </summary>
    /// <param name="pluginId">The plug-in id.</param>
    /// <returns>The plug-in's service provider.</returns>
    /// <exception cref="PluginException">The plug-in is not loaded.</exception>
    public IServiceProvider GetPluginServices(string pluginId)
    {
        lock (_gate)
        {
            EnsureLoaded(pluginId);
            return _plugins[pluginId].Services;
        }
    }

    /// <summary>Gets all implementations of a service type across all loaded plug-ins, in load order.</summary>
    /// <typeparam name="TService">The service type.</typeparam>
    /// <returns>The implementations.</returns>
    public IReadOnlyList<TService> GetServices<TService>()
        where TService : class
        => ResolveAll(typeof(TService)).Cast<TService>().ToList();

    /// <summary>
    /// Gets a live view on all implementations of an extension point, with notifications when
    /// implementers are loaded or unloaded. Only useful for types from shared assemblies; plug-ins
    /// inject <see cref="IExtensions{T}"/> instead. Remove your <see cref="IExtensions{T}.Changed"/>
    /// handlers when you no longer need them.
    /// </summary>
    /// <typeparam name="TService">The extension point.</typeparam>
    /// <returns>The view.</returns>
    public IExtensions<TService> GetExtensions<TService>()
        where TService : class
        => new ExtensionSet<TService>(_extensions);

    /// <summary>Unloads all plug-ins.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            while (_plugins.InLoadOrder.Count > 0)
            {
                Unload(_plugins.InLoadOrder[0].Id);
            }
        }
    }

    private void EnsureLoaded(string pluginId)
    {
        if (!_plugins.Contains(pluginId))
        {
            throw new PluginException($"Plug-in '{pluginId}' is not loaded.");
        }
    }

    private List<object> ResolveAll(Type serviceType)
    {
        lock (_gate)
        {
            return _plugins.ResolveAll(serviceType);
        }
    }

    private List<LoadedPlugin> LivePlugins()
    {
        lock (_gate)
        {
            return [.. _plugins.InLoadOrder];
        }
    }

    private void LoadPlanned(IReadOnlyList<PlannedLoad> plan)
    {
        foreach (var step in plan)
        {
            var dependencies = step.DependencyIds.Select(id => _plugins[id]).ToList();
            _lifecycle.Start(step.Plugin, dependencies, _plugins.Add, _plugins.Remove);
            foreach (var error in _extensions.Notify(_plugins[step.Plugin.Id], ExtensionChange.Added))
            {
                Trace.TraceWarning($"Splicer: an IExtensions handler failed after '{step.Plugin.Id}' was loaded: {error}");
            }

            PluginLoaded?.Invoke(this, new PluginEventArgs(step.Plugin));
        }
    }

    private UnloadResult UnloadAll(List<string> order)
    {
        var result = new UnloadResult(_leakDetector);
        foreach (var id in order)
        {
            UnloadCore(id, result);
        }

        return result;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void UnloadCore(string id, UnloadResult result)
    {
        var plugin = _plugins[id];
        PluginUnloading?.Invoke(this, new PluginEventArgs(plugin.Descriptor));
        foreach (var error in _extensions.Notify(plugin, ExtensionChange.Removed))
        {
            result.AddStopError(id, error);
        }

        _plugins.Remove(id);
        PluginLifecycle.Stop(plugin, result);
        PluginUnloaded?.Invoke(this, new PluginEventArgs(plugin.Descriptor));
    }
}
