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
        var pluginLifecycle = new PluginLifecycle(_shared, new PluginServiceBuilder(hostServiceProvider, hostServices, splicerOptions, _shared, _extensionRegistry), splicerOptions.DisposePluginMeters);
        _pluginTransitions = new PluginTransitions(_pluginTable, pluginLifecycle, _extensionRegistry, this);
        _leakDetector = new LeakDetector(_shared, hostServiceProvider, _pluginTable.Snapshot, this, _extensionRegistry);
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
    /// Reads what Splicer knows about a plug-in folder, without loading any of its assemblies: the
    /// metadata is read straight from the files. Works whether the plug-in is loaded or not; use
    /// <see cref="IsLoaded"/> to find out.
    /// </summary>
    /// <param name="pluginDirectory">The plug-in's folder.</param>
    /// <returns>The descriptor.</returns>
    /// <exception cref="PluginException">The folder does not exist or contains neither a valid plug-in nor contracts.</exception>
    public static PluginDescriptor Inspect(string pluginDirectory)
    {
        return PluginDescriptor.Read(pluginDirectory);
    }

    /// <summary>
    /// Reads every plug-in folder below <paramref name="rootDirectory"/> without loading any
    /// assembly, for example to list installed plug-ins whether they are loaded or not. The folders are
    /// the ones <see cref="LoadAll(string)"/> would load: subfolders with DLLs.
    /// </summary>
    /// <param name="rootDirectory">The folder that contains one subfolder per plug-in.</param>
    /// <returns>One entry per plug-in folder, with its descriptor or the reason it cannot be read.</returns>
    /// <exception cref="IOException">The root folder cannot be listed.</exception>
    /// <exception cref="UnauthorizedAccessException">The root folder cannot be listed.</exception>
    public static IReadOnlyList<PluginInspection> InspectAll(string rootDirectory)
    {
        var inspections = new List<PluginInspection>();
        foreach (var dir in PluginPaths.PluginFolders(rootDirectory))
        {
            try
            {
                var pluginDescriptor = PluginDescriptor.Read(dir);
                inspections.Add(new PluginInspection(pluginDescriptor.Directory, pluginDescriptor, error: null));
            }
            catch (PluginException ex)
            {
                inspections.Add(new PluginInspection(PluginPaths.Normalize(dir), descriptor: null, ex.Message));
            }
        }

        return inspections;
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
            _pluginTransitions.LoadOrThrow(_dependencyResolver.Plan(_pluginTable.Descriptors(), [pluginDescriptor]), unloadResult: null);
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
        return LoadAll(rootDirectory, filter: null);
    }

    /// <summary>
    /// Loads the plug-ins from the subfolders of <paramref name="rootDirectory"/> that
    /// <paramref name="filter"/> accepts and that are not loaded yet, dependencies first. Hosts use it
    /// to load in phases, for example plug-ins that declare an attribute of the host first
    /// (<see cref="PluginDescriptor.AssemblyAttributes"/>), then the rest with a second call.
    /// Otherwise it works like <see cref="LoadAll(string)"/>.
    /// </summary>
    /// <remarks>
    /// The filter sees each readable folder's descriptor, without the plug-in being loaded, and is
    /// called outside the host's lock. Folders it rejects are skipped without an error. Folders that
    /// are already loaded are skipped whatever the filter says, so later calls over the same root load
    /// only the rest. Folders that cannot be read cannot be filtered: they are skipped too and only
    /// reported by a call without a filter. Dependencies on plug-ins loaded by earlier calls work; a
    /// plug-in that depends on a rejected plug-in that is not loaded yet fails as a missing dependency.
    /// A filter must therefore also accept the contract packages that accepted plug-ins need.
    /// </remarks>
    /// <param name="rootDirectory">The folder that contains one subfolder per plug-in.</param>
    /// <param name="filter">Decides which plug-ins to load, or null to load all.</param>
    /// <returns>The newly loaded plug-ins in load order.</returns>
    /// <exception cref="PluginException">See <see cref="LoadAll(string)"/>.</exception>
    /// <exception cref="ObjectDisposedException">The host has been disposed.</exception>
    public IReadOnlyList<PluginDescriptor> LoadAll(string rootDirectory, Func<PluginDescriptor, bool>? filter)
    {
        var failed = new Dictionary<string, string>(PluginKeyFormat.Comparer); // by key, or by folder if unreadable
        var descriptors = new List<PluginDescriptor>();
        foreach (var dir in PluginPaths.PluginFolders(rootDirectory))
        {
            try
            {
                descriptors.Add(PluginDescriptor.Read(dir));
            }
            catch (PluginException ex) when (filter is null)
            {
                failed[dir] = ex.Message;
            }
            catch (PluginException)
            {
                // Cannot be filtered; reported by a call without a filter.
            }
        }

        List<PluginDescriptor> rejected = filter is null ? [] : descriptors.Where(d => !filter(d)).ToList();
        descriptors.RemoveAll(rejected.Contains);
        lock (_gateLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            // By folder, not by key: a new release in a loaded folder may have changed its key
            descriptors.RemoveAll(d => _pluginTable.InLoadOrder.Any(p => PluginPaths.Comparer.Equals(p.Descriptor.Directory, d.Directory)));
            return _pluginTransitions.LoadOrThrow(_dependencyResolver.Plan(_pluginTable.Descriptors(), descriptors, failed, rejected), unloadResult: null, failed);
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
            return _pluginTransitions.Unload(_pluginTable.UnloadOrder(_pluginTable.Require(pluginKey).Key), _leakDetector);
        }
    }

    /// <summary>
    /// Gets the plug-ins that <see cref="Unload"/> and <see cref="Reload"/> of
    /// <paramref name="pluginKey"/> would unload with it: all loaded plug-ins that depend on it, directly
    /// or indirectly, in unload order (dependents of dependents first), without the plug-in itself.
    /// Hosts use it to ask for confirmation before unloading.
    /// </summary>
    /// <param name="pluginKey">The plug-in key.</param>
    /// <returns>The keys of the dependents in unload order; empty if nothing depends on the plug-in.</returns>
    /// <exception cref="PluginException">The plug-in is not loaded.</exception>
    public IReadOnlyList<string> GetDependents(string pluginKey)
    {
        lock (_gateLock)
        {
            var order = _pluginTable.UnloadOrder(_pluginTable.Require(pluginKey).Key);
            order.RemoveAt(order.Count - 1); // the plug-in itself comes last
            return order;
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

            var unloadResult = _pluginTransitions.Unload(order, _leakDetector);
            return new ReloadResult(unloadResult, _pluginTransitions.LoadOrThrow(plan, unloadResult));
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
    {
        return _pluginTable.ResolveAll(typeof(TService)).Cast<TService>().ToList();
    }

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
    {
        return _extensionRegistry.CreateForHost<TService>();
    }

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
                foreach (var pluginError in _pluginTransitions.Unload(_pluginTable.UnloadOrder(_pluginTable.InLoadOrder[0].Key), _leakDetector).StopErrors)
                {
                    Trace.TraceWarning($"Splicer: error while unloading plug-ins on dispose: {pluginError}");
                }
            }
        }
    }

    /// <inheritdoc />
    void IPluginHostEvents.OnLoaded(PluginDescriptor pluginDescriptor)
    {
        PluginLoaded?.Invoke(this, new PluginEventArgs(pluginDescriptor));
    }

    /// <inheritdoc />
    void IPluginHostEvents.OnUnloading(PluginDescriptor pluginDescriptor)
    {
        PluginUnloading?.Invoke(this, new PluginEventArgs(pluginDescriptor));
    }

    /// <inheritdoc />
    void IPluginHostEvents.OnUnloaded(PluginDescriptor pluginDescriptor)
    {
        PluginUnloaded?.Invoke(this, new PluginEventArgs(pluginDescriptor));
    }
}
