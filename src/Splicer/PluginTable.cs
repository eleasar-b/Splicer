using System.Runtime.CompilerServices;

namespace Splicer;

/// <summary>The loaded plug-ins, by key and in load order. Not thread-safe; the host locks.</summary>
internal sealed class PluginTable
{
    private readonly Dictionary<string, LoadedPlugin> _byKey = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<LoadedPlugin> _loadOrder = [];
    private readonly HashSet<LoadedPlugin> _unloading = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gets the loaded plug-ins in load order.</summary>
    public IReadOnlyList<LoadedPlugin> InLoadOrder => _loadOrder;

    /// <summary>Gets a loaded plug-in.</summary>
    /// <param name="key">The plug-in key.</param>
    public LoadedPlugin this[string key] => _byKey[key];

    /// <summary>Gets a loaded plug-in.</summary>
    /// <param name="key">The plug-in key.</param>
    /// <returns>The plug-in.</returns>
    /// <exception cref="PluginException">The plug-in is not loaded.</exception>
    public LoadedPlugin Require(string key)
        => _byKey.TryGetValue(key, out var plugin) ? plugin : throw new PluginException($"Plug-in '{key}' is not loaded.");

    /// <summary>Checks whether a plug-in is loaded.</summary>
    /// <param name="key">The plug-in key.</param>
    /// <returns>True if it is loaded.</returns>
    public bool Contains(string key) => _byKey.ContainsKey(key);

    /// <summary>Adds a plug-in at the end of the load order.</summary>
    /// <param name="plugin">The plug-in.</param>
    public void Add(LoadedPlugin plugin)
    {
        _byKey.Add(plugin.Key, plugin);
        _loadOrder.Add(plugin);
    }

    /// <summary>Removes exactly this plug-in instance if it is present.</summary>
    /// <param name="plugin">The plug-in.</param>
    public void Remove(LoadedPlugin plugin)
    {
        if (_byKey.TryGetValue(plugin.Key, out var current) && ReferenceEquals(current, plugin))
        {
            _byKey.Remove(plugin.Key);
            _loadOrder.Remove(plugin);
        }

        _unloading.Remove(plugin);
    }

    /// <summary>
    /// Marks a plug-in as being unloaded: it stays in the table, but its services are no longer
    /// returned by <see cref="ResolveAll"/>, so handlers that refresh their extension list while it
    /// is removed do not pick it up again.
    /// </summary>
    /// <param name="plugin">The plug-in.</param>
    public void MarkUnloading(LoadedPlugin plugin) => _unloading.Add(plugin);

    /// <summary>Gets the descriptors of all loaded plug-ins in load order.</summary>
    /// <returns>The descriptors.</returns>
    public List<PluginDescriptor> Descriptors() => _loadOrder.Select(p => p.Descriptor).ToList();

    /// <summary>Gets the plug-ins that registered <paramref name="serviceType"/> themselves, in load order.</summary>
    /// <param name="serviceType">The service type.</param>
    /// <returns>The plug-ins.</returns>
    public IEnumerable<LoadedPlugin> Owners(Type serviceType)
        => _loadOrder.Where(p => p.OwnServiceTypes.Contains(serviceType) && !_unloading.Contains(p));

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
        => Owners(serviceType).SelectMany(p => p.ResolveOwn(serviceType)).ToList();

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

    private void Collect(string key, List<string> order)
    {
        if (order.Contains(key, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        foreach (var plugin in _loadOrder)
        {
            if (plugin.Dependencies.Any(d => string.Equals(d.Key, key, StringComparison.OrdinalIgnoreCase)))
            {
                Collect(plugin.Key, order);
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
        foreach (var (key, replacement) in keys.Zip(fresh))
        {
            var current = _byKey[key].Descriptor;
            if (current.Id != replacement.Id)
            {
                throw new PluginException(
                    $"The folder '{replacement.Directory}' now contains a different plug-in (id {replacement.Id} instead of " +
                    $"{current.Id}). Unload '{key}' and load the new plug-in instead.");
            }
        }
    }
}
