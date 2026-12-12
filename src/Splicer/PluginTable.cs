using System.Runtime.CompilerServices;

namespace Splicer;

/// <summary>The loaded plug-ins, by id and in load order. Not thread-safe; the host locks.</summary>
internal sealed class PluginTable
{
    private readonly Dictionary<string, LoadedPlugin> _byId = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<LoadedPlugin> _loadOrder = [];
    private readonly HashSet<LoadedPlugin> _unloading = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gets the loaded plug-ins in load order.</summary>
    public IReadOnlyList<LoadedPlugin> InLoadOrder => _loadOrder;

    /// <summary>Gets a loaded plug-in.</summary>
    /// <param name="id">The plug-in id.</param>
    public LoadedPlugin this[string id] => _byId[id];

    /// <summary>Gets a loaded plug-in.</summary>
    /// <param name="id">The plug-in id.</param>
    /// <returns>The plug-in.</returns>
    /// <exception cref="PluginException">The plug-in is not loaded.</exception>
    public LoadedPlugin Require(string id)
        => _byId.TryGetValue(id, out var plugin) ? plugin : throw new PluginException($"Plug-in '{id}' is not loaded.");

    /// <summary>Checks whether a plug-in is loaded.</summary>
    /// <param name="id">The plug-in id.</param>
    /// <returns>True if it is loaded.</returns>
    public bool Contains(string id) => _byId.ContainsKey(id);

    /// <summary>Adds a plug-in at the end of the load order.</summary>
    /// <param name="plugin">The plug-in.</param>
    public void Add(LoadedPlugin plugin)
    {
        _byId.Add(plugin.Id, plugin);
        _loadOrder.Add(plugin);
    }

    /// <summary>Removes exactly this plug-in instance if it is present.</summary>
    /// <param name="plugin">The plug-in.</param>
    public void Remove(LoadedPlugin plugin)
    {
        if (_byId.TryGetValue(plugin.Id, out var current) && ReferenceEquals(current, plugin))
        {
            _byId.Remove(plugin.Id);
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
    /// <param name="id">The plug-in id.</param>
    /// <returns>The ids in unload order.</returns>
    public List<string> UnloadOrder(string id)
    {
        var order = new List<string>();
        Collect(id, order);
        return order;
    }

    private void Collect(string id, List<string> order)
    {
        if (order.Contains(id, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        foreach (var plugin in _loadOrder)
        {
            if (plugin.Dependencies.Any(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase)))
            {
                Collect(plugin.Id, order);
            }
        }

        order.Add(_byId[id].Id);
    }
}
