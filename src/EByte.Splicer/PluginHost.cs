using System.Diagnostics;
using System.Runtime.CompilerServices;
using EByte.Splicer.Diagnostics;
using EByte.Splicer.Extensions;
using EByte.Splicer.Lifecycle;
using EByte.Splicer.Loading;
using EByte.Splicer.Metadata;
using EByte.Splicer.Services;
using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer;

/// <summary>
/// Loads plug-ins into their own collectible load contexts, gives each one its own
/// Microsoft.Extensions.DependencyInjection container, connects them and unloads them completely
/// again. Thread-safe.
/// </summary>
/// <remarks>
/// Plug-in start and stop code, <see cref="IExtensions{T}.Changed"/> handlers and the host's events
/// run while the host holds its lock. They may call the host's read methods on the same thread, but
/// must not load, unload or reload plug-ins, and must not wait for another thread that uses the host:
/// that deadlocks.
/// </remarks>
public sealed class PluginHost : IDisposable, IPluginHostEvents
{
    private readonly Lock _gateLock = new();
    private readonly PluginTable _pluginTable;
    private readonly HashSet<string> _shared;
    private readonly DependencyResolver _dependencyResolver;
    private readonly ExtensionRegistry _extensionRegistry;
    private readonly PluginTransitions _pluginTransitions;
    private readonly LeakDetector _leakDetector;
    private bool _disposed;

    /// <summary>Initializes a host without host services. Use <c>AddSplicer</c> to integrate with a host's container.</summary>
    /// <param name="splicerOptions">Optional options.</param>
    public PluginHost(SplicerOptions? splicerOptions = null)
        : this(splicerOptions ?? new SplicerOptions(), hostServiceProvider: null, hostServices: null)
    {
    }

    /// <summary>Initializes a host that exposes host services to plug-ins.</summary>
    /// <param name="splicerOptions">The options.</param>
    /// <param name="hostServiceProvider">The host's service provider.</param>
    /// <param name="hostServices">The host's registrations.</param>
    internal PluginHost(SplicerOptions splicerOptions, IServiceProvider? hostServiceProvider, IEnumerable<ServiceDescriptor>? hostServices)
    {
        _pluginTable = new PluginTable(_gateLock);
        _shared = splicerOptions.AllSharedAssemblies();
        _dependencyResolver = new DependencyResolver(_shared);
        _extensionRegistry = new ExtensionRegistry(_pluginTable.ResolveAll);
        var pluginLifecycle = new PluginLifecycle(_shared, new PluginServiceBuilder(hostServiceProvider, hostServices, splicerOptions, _shared, _extensionRegistry));
        _pluginTransitions = new PluginTransitions(_pluginTable, pluginLifecycle, _extensionRegistry, this);
        _leakDetector = new LeakDetector(_shared, hostServiceProvider, LivePlugins, this, _extensionRegistry);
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
            lock (_gateLock)
            {
                return _pluginTable.Descriptors();
            }
        }
    }

    /// <summary>Checks whether a plug-in is loaded.</summary>
    /// <param name="pluginKey">The plug-in key.</param>
    /// <returns>True if the plug-in is loaded.</returns>
    public bool IsLoaded(string pluginKey)
    {
        lock (_gateLock)
        {
            return _pluginTable.Contains(pluginKey);
        }
    }

    /// <summary>
    /// Loads and starts the plug-in in the given folder. Plug-ins whose contracts it references
    /// must already be loaded.
    /// </summary>
    /// <param name="pluginDirectory">The plug-in's folder.</param>
    /// <returns>The loaded plug-in.</returns>
    /// <exception cref="PluginException">The plug-in cannot be loaded.</exception>
    /// <exception cref="ObjectDisposedException">The host has been disposed.</exception>
    public PluginDescriptor Load(string pluginDirectory)
    {
        var pluginDescriptor = PluginDescriptor.Read(pluginDirectory);
        lock (_gateLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            LoadPlanned(_dependencyResolver.Plan(_pluginTable.Descriptors(), [pluginDescriptor]), unloadResult: null);
            return pluginDescriptor;
        }
    }

    /// <summary>
    /// Loads all plug-ins from the subfolders of <paramref name="rootDirectory"/> that are not loaded
    /// yet, dependencies first. Subfolders without DLLs are skipped.
    /// </summary>
    /// <param name="rootDirectory">The folder that contains one subfolder per plug-in.</param>
    /// <returns>The newly loaded plug-ins in load order.</returns>
    /// <exception cref="PluginException">
    /// Some plug-ins cannot be loaded: a folder cannot be read, a plug-in's dependencies are missing or
    /// incompatible, or it fails to start. Those plug-ins and the plug-ins that depend on them are
    /// skipped; the others are loaded anyway and listed in <see cref="PluginException.Loaded"/>.
    /// Nothing is loaded if two folders contain the same key or id, a folder contains a plug-in that
    /// is already loaded from another folder, or dependencies are circular.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The host has been disposed.</exception>
    public IReadOnlyList<PluginDescriptor> LoadAll(string rootDirectory)
    {
        var failed = new Dictionary<string, string>(PluginKeyFormat.Comparer); // by key, or by folder if unreadable
        var descriptors = new List<PluginDescriptor>();
        foreach (var dir in Directory.EnumerateDirectories(rootDirectory).Where(dir => Directory.EnumerateFiles(dir, "*.dll").Any()))
        {
            try
            {
                descriptors.Add(PluginDescriptor.Read(dir));
            }
            catch (PluginException ex)
            {
                failed[dir] = ex.Message;
            }
        }

        lock (_gateLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            // By folder, not by key: a new release in a loaded folder may have changed its key
            descriptors.RemoveAll(d => _pluginTable.InLoadOrder.Any(p => PluginPaths.Comparer.Equals(p.Descriptor.Directory, d.Directory)));
            return LoadPlanned(_dependencyResolver.Plan(_pluginTable.Descriptors(), descriptors, failed), unloadResult: null, failed);
        }
    }

    /// <summary>
    /// Unloads a plug-in. All plug-ins that depend on it (directly or indirectly) are stopped and
    /// unloaded first.
    /// </summary>
    /// <param name="pluginKey">The plug-in key.</param>
    /// <returns>
    /// The result. Use <see cref="UnloadResult.WaitForCollection"/> to check whether the assemblies
    /// are actually gone from memory, and <see cref="UnloadResult.DiagnoseLeaks"/> to find out why not.
    /// </returns>
    /// <exception cref="PluginException">The plug-in is not loaded.</exception>
    public UnloadResult Unload(string pluginKey)
    {
        lock (_gateLock)
        {
            return UnloadAll(_pluginTable.UnloadOrder(_pluginTable.Require(pluginKey).Key));
        }
    }

    /// <summary>
    /// Reloads a plug-in and everything that depends on it from their folders, e.g. after its DLL
    /// was replaced. The new files are read and checked before anything is unloaded, so a broken or
    /// incompatible file leaves the running version in place. A start failure is different: the old
    /// generation is already unloaded then.
    /// </summary>
    /// <param name="pluginKey">The plug-in key.</param>
    /// <returns>The old generation's unload result and the newly loaded plug-ins.</returns>
    /// <exception cref="PluginException">
    /// The plug-in is not loaded, or the new files cannot be loaded or contain a plug-in with a different
    /// id (nothing was unloaded then), or a
    /// plug-in failed to start: it and its dependents stay unloaded, the others are loaded anyway.
    /// <see cref="PluginException.Unloaded"/> then holds the old generation.
    /// </exception>
    public ReloadResult Reload(string pluginKey)
    {
        lock (_gateLock)
        {
            var order = _pluginTable.UnloadOrder(_pluginTable.Require(pluginKey).Key);
            var fresh = order.Select(key => PluginDescriptor.Read(_pluginTable[key].Descriptor.Directory)).ToList();
            _pluginTable.CheckSameIds(order, fresh);
            var remaining = _pluginTable.Descriptors().Where(d => !order.Contains(d.Key, PluginKeyFormat.Comparer));
            var plan = _dependencyResolver.Plan(remaining, fresh);

            var unloadResult = UnloadAll(order);
            return new ReloadResult(unloadResult, LoadPlanned(plan, unloadResult));
        }
    }

    /// <summary>
    /// Gets a service registered by a plug-in, for use by the host. Only useful for service types
    /// from shared assemblies. As long as the host holds the instance, the plug-in cannot be collected.
    /// </summary>
    /// <typeparam name="TService">The service type.</typeparam>
    /// <returns>The service of the most recently loaded plug-in that registered it, or null. Transients are yours to dispose.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public TService? GetService<TService>()
        where TService : class
    {
        lock (_gateLock)
        {
            return _pluginTable.Owners(typeof(TService)).LastOrDefault()?.Services.CreateScope().ServiceProvider.GetService<TService>();
        }
    }

    /// <summary>
    /// Gets a loaded plug-in's own service provider, for integrations that work per plug-in (such as
    /// <c>EByte.Splicer.AspNetCore</c>). Drop every reference to it, and to the services it created,
    /// when the plug-in is unloaded (<see cref="PluginUnloading"/>); otherwise the plug-in stays in memory.
    /// </summary>
    /// <param name="pluginKey">The plug-in key.</param>
    /// <returns>The plug-in's service provider.</returns>
    /// <exception cref="PluginException">The plug-in is not loaded.</exception>
    public IServiceProvider GetPluginServices(string pluginKey)
    {
        lock (_gateLock)
        {
            return _pluginTable.Require(pluginKey).Services;
        }
    }

    /// <summary>Gets all implementations of a service type across all loaded plug-ins, in load order.</summary>
    /// <typeparam name="TService">The service type.</typeparam>
    /// <returns>The implementations. Transient and scoped instances are yours to dispose.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public IReadOnlyList<TService> GetServices<TService>()
        where TService : class
        => _pluginTable.ResolveAll(typeof(TService)).Cast<TService>().ToList();

    /// <summary>
    /// Gets a live view on all implementations of an extension point, with notifications when
    /// implementers are loaded or unloaded. Only useful for types from shared assemblies; plug-ins
    /// inject <see cref="IExtensions{T}"/> instead. Remove your <see cref="IExtensions{T}.Changed"/>
    /// handlers when you no longer need them.
    /// </summary>
    /// <typeparam name="TService">The extension point.</typeparam>
    /// <returns>The view.</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TService"/> comes from a plug-in.</exception>
    public IExtensions<TService> GetExtensions<TService>()
        where TService : class
        => _extensionRegistry.CreateForHost<TService>();

    /// <summary>
    /// Unloads all plug-ins. Errors are written to <see cref="Trace"/>. Afterwards the host cannot
    /// load plug-ins any more.
    /// </summary>
    public void Dispose()
    {
        lock (_gateLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            while (_pluginTable.InLoadOrder.Count > 0)
            {
                foreach (var pluginError in UnloadAll(_pluginTable.UnloadOrder(_pluginTable.InLoadOrder[0].Key)).StopErrors)
                {
                    Trace.TraceWarning($"Splicer: error while unloading plug-ins on dispose: {pluginError}");
                }
            }
        }
    }

    /// <inheritdoc />
    void IPluginHostEvents.OnLoaded(PluginDescriptor pluginDescriptor) => PluginLoaded?.Invoke(this, new PluginEventArgs(pluginDescriptor));

    /// <inheritdoc />
    void IPluginHostEvents.OnUnloading(PluginDescriptor pluginDescriptor) => PluginUnloading?.Invoke(this, new PluginEventArgs(pluginDescriptor));

    /// <inheritdoc />
    void IPluginHostEvents.OnUnloaded(PluginDescriptor pluginDescriptor) => PluginUnloaded?.Invoke(this, new PluginEventArgs(pluginDescriptor));

    private List<LoadedPlugin> LivePlugins()
    {
        lock (_gateLock)
        {
            return [.. _pluginTable.InLoadOrder];
        }
    }

    private List<PluginDescriptor> LoadPlanned(IReadOnlyList<PlannedLoad> plan, UnloadResult? unloadResult, Dictionary<string, string>? failed = null)
    {
        var (loaded, failures) = _pluginTransitions.Load(plan, failed);
        if (failures.Count > 0)
        {
            throw new PluginException(string.Join(Environment.NewLine, failures), loaded, unloadResult);
        }

        return loaded;
    }

    private UnloadResult UnloadAll(List<string> order)
    {
        var unloadResult = new UnloadResult(_leakDetector);
        _pluginTransitions.Unload(order, unloadResult);
        return unloadResult;
    }
}
