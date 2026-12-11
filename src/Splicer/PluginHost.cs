using System.Reflection;
using System.Runtime.CompilerServices;

namespace Splicer;

/// <summary>
/// Loads plug-ins into their own collectible load contexts, connects them through services and
/// unloads them completely again. Thread-safe.
/// </summary>
public sealed class PluginHost : IDisposable
{
    private readonly object _gate = new();
    private readonly Dictionary<string, LoadedPlugin> _plugins = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Type, ServiceEntry> _services = [];
    private readonly HashSet<string> _shared;

    /// <param name="sharedAssemblies">
    /// Additional assembly names shared by host and plug-ins (from the default context, not unloadable).
    /// Splicer.Abstractions is always shared.
    /// </param>
    public PluginHost(IEnumerable<string>? sharedAssemblies = null)
    {
        _shared = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { typeof(IPlugin).Assembly.GetName().Name! };
        if (sharedAssemblies is not null)
            _shared.UnionWith(sharedAssemblies);
    }

    public IReadOnlyCollection<string> LoadedPlugins
    {
        get { lock (_gate) return [.. _plugins.Keys]; }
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

        var deps = new List<PluginLoadContext>();
        foreach (var depId in manifest.DependsOn)
        {
            if (!_plugins.TryGetValue(depId, out var dep))
                throw new PluginException($"Plug-in '{manifest.Id}' requires '{depId}', which is not loaded.");
            deps.Add(dep.Context);
        }

        var context = new PluginLoadContext(manifest, _shared, deps);
        var pluginContext = new PluginContext(this, manifest);
        try
        {
            var assembly = context.LoadMainAssembly();
            var entryType = FindEntryType(assembly, manifest);
            var instance = (IPlugin)Activator.CreateInstance(entryType)!;

            _plugins[manifest.Id] = new LoadedPlugin(manifest, context, instance);
            instance.Start(pluginContext);
        }
        catch (Exception ex)
        {
            _plugins.Remove(manifest.Id);
            RemoveServicesOf(manifest.Id);
            context.Unload();
            throw ex as PluginException ?? new PluginException($"Plug-in '{manifest.Id}' could not be loaded: {ex.Message}", ex);
        }
    }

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

        try { plugin.Instance.Stop(); }
        catch (Exception ex) { result.AddStopError(id, ex); }

        RemoveServicesOf(id);
        plugin.Context.Unload();
        result.Add(id, new WeakReference(plugin.Context, trackResurrection: false));
    }

    // ---- Service registry ----------------------------------------------------------------------

    /// <summary>
    /// Gets a service provided by a plug-in, for use by the host. Note: as long as the host holds on
    /// to the returned instance, the providing plug-in cannot be collected from memory.
    /// </summary>
    public TService? GetService<TService>() where TService : class
    {
        lock (_gate)
            return _services.TryGetValue(typeof(TService), out var entry) ? (TService)entry.Instance : null;
    }

    internal void Provide(PluginManifest owner, Type serviceType, object implementation)
    {
        if (!serviceType.IsInstanceOfType(implementation))
            throw new PluginException($"The implementation does not match '{serviceType}'.");
        lock (_gate)
        {
            if (_services.TryGetValue(serviceType, out var existing))
                throw new PluginException(
                    $"'{owner.Id}' wants to provide '{serviceType.FullName}', but '{existing.Owner}' already does.");
            _services[serviceType] = new ServiceEntry(owner.Id, implementation);
        }
    }

    internal object? Find(PluginManifest requester, Type serviceType)
    {
        lock (_gate)
        {
            if (!_services.TryGetValue(serviceType, out var entry))
                return null;
            if (!string.Equals(entry.Owner, requester.Id, StringComparison.OrdinalIgnoreCase)
                && !DependsOnTransitively(requester, entry.Owner))
                throw new PluginException(
                    $"'{requester.Id}' uses '{serviceType.FullName}' from '{entry.Owner}', " +
                    $"so it must list '{entry.Owner}' in 'dependsOn'.");
            return entry.Instance;
        }
    }

    private bool DependsOnTransitively(PluginManifest m, string targetId)
    {
        foreach (var dep in m.DependsOn)
        {
            if (string.Equals(dep, targetId, StringComparison.OrdinalIgnoreCase)) return true;
            if (_plugins.TryGetValue(dep, out var d) && DependsOnTransitively(d.Manifest, targetId)) return true;
        }
        return false;
    }

    private void RemoveServicesOf(string pluginId)
    {
        foreach (var key in _services.Where(kv => string.Equals(kv.Value.Owner, pluginId, StringComparison.OrdinalIgnoreCase))
                                     .Select(kv => kv.Key).ToList())
            _services.Remove(key);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            while (_plugins.Count > 0)
                Unload(_plugins.Keys.First());
        }
    }

    private sealed record LoadedPlugin(PluginManifest Manifest, PluginLoadContext Context, IPlugin Instance);

    private sealed record ServiceEntry(string Owner, object Instance);

    private sealed class PluginContext(PluginHost host, PluginManifest manifest) : IPluginContext
    {
        public string PluginId => manifest.Id;

        public void Provide<TService>(TService implementation) where TService : class
            => host.Provide(manifest, typeof(TService), implementation);

        public TService? Find<TService>() where TService : class
            => (TService?)host.Find(manifest, typeof(TService));

        public TService Require<TService>() where TService : class
            => Find<TService>() ?? throw new PluginException(
                $"'{manifest.Id}' requires '{typeof(TService).FullName}', but no plug-in provides it.");
    }
}
