using System.Runtime.CompilerServices;
using EByte.Splicer.Loading;
using EByte.Splicer.Metadata;

namespace EByte.Splicer.Lifecycle;

/// <summary>
/// The loaded plug-ins, by key and in load order. Not thread-safe; the host locks. Only
/// <see cref="Owners"/> and <see cref="ResolveAll"/> may be called without the lock: other threads
/// then see a snapshot that leaves out plug-ins that are still starting.
/// </summary>
/// <param name="gateLock">The host's lock.</param>
internal sealed class PluginTable(Lock gateLock)
{
    private readonly Dictionary<string, LoadedPlugin> _byKey = new(PluginKeyFormat.Comparer);
    private readonly List<LoadedPlugin> _loadOrder = [];
    private readonly HashSet<LoadedPlugin> _unloading = new(ReferenceEqualityComparer.Instance);
    private volatile LoadedPlugin[] _resolvable = []; // started and not unloading, in load order

    /// <summary>Gets the loaded plug-ins in load order.</summary>
    public IReadOnlyList<LoadedPlugin> InLoadOrder => _loadOrder;

    /// <summary>Gets a loaded plug-in.</summary>
    /// <param name="key">The plug-in key.</param>
    public LoadedPlugin this[string key] => _byKey[key];

    /// <summary>Copies the loaded plug-ins in load order; takes the host's lock, so any thread may call it.</summary>
    /// <returns>The copy.</returns>
    public List<LoadedPlugin> Snapshot()
    {
        lock (gateLock)
        {
            return [.. _loadOrder];
        }
    }

    /// <summary>Gets a loaded plug-in.</summary>
    /// <param name="key">The plug-in key.</param>
    /// <returns>The plug-in.</returns>
    /// <exception cref="PluginException">The plug-in is not loaded.</exception>
    public LoadedPlugin Require(string key)
    {
        return _byKey.TryGetValue(key, out var loadedPlugin) ? loadedPlugin : throw new PluginException($"Plug-in '{key}' is not loaded.");
    }

    /// <summary>Checks whether a plug-in is loaded.</summary>
    /// <param name="key">The plug-in key.</param>
    /// <returns>True if it is loaded.</returns>
    public bool Contains(string key)
    {
        return _byKey.ContainsKey(key);
    }

    /// <summary>Adds a plug-in at the end of the load order.</summary>
    /// <param name="loadedPlugin">The plug-in.</param>
    public void Add(LoadedPlugin loadedPlugin)
    {
        _byKey.Add(loadedPlugin.Key, loadedPlugin);
        _loadOrder.Add(loadedPlugin);
    }

    /// <summary>
    /// Lets other threads resolve the plug-ins that have finished starting. Until then only the
    /// thread that holds the host's lock sees them, so a start that fails hands nothing out.
    /// </summary>
    public void PublishStarted()
    {
        UpdateResolvable();
    }

    /// <summary>Removes exactly this plug-in instance if it is present.</summary>
    /// <param name="loadedPlugin">The plug-in.</param>
    public void Remove(LoadedPlugin loadedPlugin)
    {
        if (_byKey.TryGetValue(loadedPlugin.Key, out var currentLoadedPlugin) && ReferenceEquals(currentLoadedPlugin, loadedPlugin))
        {
            _byKey.Remove(loadedPlugin.Key);
            _loadOrder.Remove(loadedPlugin);
        }

        _unloading.Remove(loadedPlugin);
        UpdateResolvable();
    }

    /// <summary>
    /// Marks a plug-in as being unloaded: it stays in the table, but its services are no longer
    /// returned by <see cref="ResolveAll"/>, so handlers that refresh their extension list while it
    /// is removed do not pick it up again.
    /// </summary>
    /// <param name="loadedPlugin">The plug-in.</param>
    public void MarkUnloading(LoadedPlugin loadedPlugin)
    {
        _unloading.Add(loadedPlugin);
        UpdateResolvable();
    }

    /// <summary>Gets the descriptors of all loaded plug-ins in load order.</summary>
    /// <returns>The descriptors.</returns>
    public List<PluginDescriptor> Descriptors()
    {
        return _loadOrder.Select(p => p.Descriptor).ToList();
    }

    /// <summary>Gets the plug-ins that registered <paramref name="serviceType"/> themselves, in load order.</summary>
    /// <param name="serviceType">The service type.</param>
    /// <returns>The plug-ins.</returns>
    public IEnumerable<LoadedPlugin> Owners(Type serviceType)
    {
        return (gateLock.IsHeldByCurrentThread ? Resolvable() : _resolvable).Where(p => p.Registers(serviceType));
    }

    /// <summary>
    /// Resolves the implementations of a service type that the plug-ins registered themselves. A
    /// dependent's container also forwards its dependencies' services; those are skipped here, so
    /// each implementation appears once.
    /// </summary>
    /// <param name="serviceType">The service type.</param>
    /// <returns>The implementations, in load order.</returns>
    // NoInlining: the resolved plug-in objects must not stay in a caller's stack frame.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public List<object> ResolveAll(Type serviceType)
    {
        return Owners(serviceType).SelectMany(p => p.ResolveOwn(serviceType)).ToList();
    }

    /// <summary>
    /// Gets a plug-in and everything that depends on it, directly or indirectly, in unload order:
    /// dependents first, the plug-in itself last.
    /// </summary>
    /// <param name="key">The plug-in key.</param>
    /// <returns>The keys in unload order.</returns>
    public List<string> UnloadOrder(string key)
    {
        var order = new List<string>();
        Collect(key, order);
        return order;
    }

    private LoadedPlugin[] Resolvable()
    {
        return [.. _loadOrder.Where(p => !_unloading.Contains(p))];
    }

    private void UpdateResolvable()
    {
        _resolvable = Resolvable();
    }

    private void Collect(string key, List<string> order)
    {
        if (order.Contains(key, PluginKeyFormat.Comparer))
        {
            return;
        }

        foreach (var loadedPlugin in _loadOrder)
        {
            if (loadedPlugin.Dependencies.Any(d => PluginKeyFormat.Comparer.Equals(d.Key, key)))
            {
                Collect(loadedPlugin.Key, order);
            }
        }

        order.Add(_byKey[key].Key);
    }

    /// <summary>Checks that reloaded folders still contain the same plug-ins, by id.</summary>
    /// <param name="keys">The keys of the loaded plug-ins.</param>
    /// <param name="fresh">The descriptors read again from their folders, in the same order.</param>
    /// <exception cref="PluginException">A folder now contains a plug-in with a different id.</exception>
    public void CheckSameIds(IReadOnlyList<string> keys, IReadOnlyList<PluginDescriptor> fresh)
    {
        foreach (var (key, replacementPluginDescriptor) in keys.Zip(fresh))
        {
            var currentPluginDescriptor = _byKey[key].Descriptor;
            if (currentPluginDescriptor.Id != replacementPluginDescriptor.Id)
            {
                throw new PluginException(
                    $"The folder '{replacementPluginDescriptor.Directory}' now contains a different plug-in (id {replacementPluginDescriptor.Id} instead of " +
                    $"{currentPluginDescriptor.Id}). Unload '{key}' and load the new plug-in instead.");
            }
        }
    }
}
