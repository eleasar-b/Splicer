using System.Reflection;
using System.Runtime.CompilerServices;

namespace Splicer;

/// <summary>
/// Lädt Plug-ins in eigene, entladbare Ladekontexte, verbindet sie über Services und entlädt sie
/// wieder vollständig. Thread-sicher.
/// </summary>
public sealed class PluginHost : IDisposable
{
    private readonly object _gate = new();
    private readonly Dictionary<string, LoadedPlugin> _plugins = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Type, ServiceEntry> _services = [];
    private readonly HashSet<string> _shared;

    /// <param name="sharedAssemblies">
    /// Zusätzliche Assembly-Namen, die Host und Plug-ins teilen (aus dem Default-Kontext, nicht entladbar).
    /// Splicer.Abstractions ist immer geteilt.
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

    /// <summary>Lädt und startet das Plug-in im angegebenen Ordner. Seine Abhängigkeiten müssen schon geladen sein.</summary>
    /// <returns>Die Id des Plug-ins.</returns>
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
    /// Lädt alle Plug-ins aus den Unterordnern von <paramref name="rootDirectory"/> in einer Reihenfolge,
    /// die ihre Abhängigkeiten erfüllt.
    /// </summary>
    public IReadOnlyList<string> LoadAll(string rootDirectory)
    {
        var manifests = Directory.EnumerateDirectories(rootDirectory)
            .Where(d => File.Exists(Path.Combine(d, PluginManifest.FileName)))
            .Select(PluginManifest.Read)
            .ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);

        var order = new List<PluginManifest>();
        var state = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase); // false = in Arbeit, true = fertig

        void Visit(PluginManifest m)
        {
            if (state.TryGetValue(m.Id, out var done))
            {
                if (!done) throw new PluginException($"Zyklische Abhängigkeit bei '{m.Id}'.");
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
    /// Entlädt ein Plug-in. Alle Plug-ins, die (direkt oder indirekt) davon abhängen, werden vorher
    /// gestoppt und ebenfalls entladen. Mit <see cref="UnloadResult.WaitForCollection"/> lässt sich
    /// prüfen, ob die Assemblies tatsächlich aus dem Speicher verschwunden sind.
    /// </summary>
    public UnloadResult Unload(string pluginId)
    {
        lock (_gate)
        {
            if (!_plugins.ContainsKey(pluginId))
                throw new PluginException($"Plug-in '{pluginId}' ist nicht geladen.");

            var order = new List<string>();
            CollectUnloadOrder(pluginId, order);

            var result = new UnloadResult();
            foreach (var id in order)
                UnloadCore(id, result);
            return result;
        }
    }

    /// <summary>Abhängige zuerst, das angefragte Plug-in zuletzt.</summary>
    private void CollectUnloadOrder(string id, List<string> order)
    {
        if (order.Contains(id, StringComparer.OrdinalIgnoreCase)) return;
        foreach (var p in _plugins.Values)
            if (p.Manifest.DependsOn.Contains(id, StringComparer.OrdinalIgnoreCase))
                CollectUnloadOrder(p.Manifest.Id, order);
        order.Add(id);
    }

    // NoInlining: lokale Variablen mit Plug-in-Typen dürfen nicht im Stack-Frame des Aufrufers
    // landen, sonst halten sie den Ladekontext am Leben.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void LoadCore(PluginManifest manifest)
    {
        if (_plugins.ContainsKey(manifest.Id))
            throw new PluginException($"Plug-in '{manifest.Id}' ist bereits geladen.");

        var deps = new List<PluginLoadContext>();
        foreach (var depId in manifest.DependsOn)
        {
            if (!_plugins.TryGetValue(depId, out var dep))
                throw new PluginException($"Plug-in '{manifest.Id}' braucht '{depId}', das nicht geladen ist.");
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
            throw ex as PluginException ?? new PluginException($"Plug-in '{manifest.Id}' konnte nicht geladen werden: {ex.Message}", ex);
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
            0 => throw new PluginException($"'{manifest.Assembly}' enthält keine öffentliche IPlugin-Implementierung."),
            _ => throw new PluginException($"'{manifest.Assembly}' enthält mehrere IPlugin-Implementierungen."),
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

    // ---- Service-Registry --------------------------------------------------------------------

    /// <summary>
    /// Holt einen Service, den ein Plug-in bereitstellt, für den Host. Achtung: Solange der Host die
    /// zurückgegebene Instanz festhält, kann das anbietende Plug-in nicht aus dem Speicher verschwinden.
    /// </summary>
    public TService? GetService<TService>() where TService : class
    {
        lock (_gate)
            return _services.TryGetValue(typeof(TService), out var entry) ? (TService)entry.Instance : null;
    }

    internal void Provide(PluginManifest owner, Type serviceType, object implementation)
    {
        if (!serviceType.IsInstanceOfType(implementation))
            throw new PluginException($"Die Implementierung passt nicht zu '{serviceType}'.");
        lock (_gate)
        {
            if (_services.TryGetValue(serviceType, out var existing))
                throw new PluginException(
                    $"'{owner.Id}' will '{serviceType.FullName}' bereitstellen, aber '{existing.Owner}' tut das schon.");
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
                    $"'{requester.Id}' nutzt '{serviceType.FullName}' von '{entry.Owner}', " +
                    $"muss '{entry.Owner}' dafür aber in 'dependsOn' angeben.");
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
                $"'{manifest.Id}' braucht '{typeof(TService).FullName}', aber kein Plug-in stellt das bereit.");
    }
}
