namespace Splicer;

/// <summary>Ergebnis von <see cref="PluginHost.Unload"/>.</summary>
public sealed class UnloadResult
{
    private readonly List<(string Id, WeakReference Context)> _contexts = [];
    private readonly List<(string Id, Exception Error)> _stopErrors = [];

    /// <summary>Entladene Plug-ins in Entladereihenfolge (Abhängige zuerst).</summary>
    public IReadOnlyList<string> UnloadedPlugins => _contexts.Select(c => c.Id).ToList();

    /// <summary>Fehler, die Plug-ins in <see cref="IPlugin.Stop"/> geworfen haben. Entladen wurde trotzdem.</summary>
    public IReadOnlyList<(string PluginId, Exception Error)> StopErrors => _stopErrors;

    /// <summary>Plug-ins, deren Ladekontext noch im Speicher ist.</summary>
    public IReadOnlyList<string> StillAlive => _contexts.Where(c => c.Context.IsAlive).Select(c => c.Id).ToList();

    internal void Add(string id, WeakReference context) => _contexts.Add((id, context));
    internal void AddStopError(string id, Exception error) => _stopErrors.Add((id, error));

    /// <summary>
    /// Stößt die Garbage Collection an, bis alle Ladekontexte samt Assemblies verschwunden sind
    /// oder die Zeit abläuft. Liefert true, wenn alles entladen ist. Bleibt etwas übrig, hält noch
    /// irgendwo eine Referenz (Event, statisches Feld, Thread, Timer ...) das Plug-in fest.
    /// </summary>
    public bool WaitForCollection(TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(5));
        while (true)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            if (_contexts.All(c => !c.Context.IsAlive)) return true;
            if (DateTime.UtcNow >= deadline) return false;
            Thread.Sleep(10);
        }
    }
}
