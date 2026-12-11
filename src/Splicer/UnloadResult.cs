namespace Splicer;

/// <summary>Result of <see cref="PluginHost.Unload"/>.</summary>
public sealed class UnloadResult
{
    private readonly List<(string Id, WeakReference Context)> _contexts = [];
    private readonly List<(string Id, Exception Error)> _stopErrors = [];

    /// <summary>Unloaded plug-ins in unload order (dependents first).</summary>
    public IReadOnlyList<string> UnloadedPlugins => _contexts.Select(c => c.Id).ToList();

    /// <summary>Exceptions that plug-ins threw in <see cref="IPlugin.Stop"/>. They were unloaded anyway.</summary>
    public IReadOnlyList<(string PluginId, Exception Error)> StopErrors => _stopErrors;

    /// <summary>Plug-ins whose load context is still in memory.</summary>
    public IReadOnlyList<string> StillAlive => _contexts.Where(c => c.Context.IsAlive).Select(c => c.Id).ToList();

    internal void Add(string id, WeakReference context) => _contexts.Add((id, context));
    internal void AddStopError(string id, Exception error) => _stopErrors.Add((id, error));

    /// <summary>
    /// Triggers garbage collection until all load contexts and their assemblies are gone or the
    /// timeout expires. Returns true if everything was unloaded. If something remains, a reference
    /// somewhere (event, static field, thread, timer ...) is still holding the plug-in.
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
