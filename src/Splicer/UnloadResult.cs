namespace Splicer;

/// <summary>Result of <see cref="PluginHost.Unload"/>.</summary>
public sealed class UnloadResult
{
    private readonly List<(string Id, WeakReference Context)> _contexts = [];
    private readonly List<(string PluginId, Exception Error)> _stopErrors = [];

    internal UnloadResult()
    {
    }

    /// <summary>Gets the unloaded plug-ins in unload order (dependents first).</summary>
    public IReadOnlyList<string> UnloadedPlugins => _contexts.Select(c => c.Id).ToList();

    /// <summary>
    /// Gets the exceptions that plug-ins threw in <see cref="IPlugin.OnStopping"/> or while their
    /// services were disposed. The plug-ins were unloaded anyway.
    /// </summary>
    public IReadOnlyList<(string PluginId, Exception Error)> StopErrors => _stopErrors;

    /// <summary>Gets the plug-ins whose load context is still in memory.</summary>
    public IReadOnlyList<string> StillAlive => _contexts.Where(c => c.Context.IsAlive).Select(c => c.Id).ToList();

    /// <summary>
    /// Triggers garbage collection until all load contexts and their assemblies are gone or the
    /// timeout expires. If something remains, a reference somewhere (event, static field, thread,
    /// timer ...) is still holding the plug-in.
    /// </summary>
    /// <param name="timeout">How long to wait. Defaults to five seconds.</param>
    /// <returns>True if everything was collected.</returns>
    public bool WaitForCollection(TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(5));
        while (true)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            if (_contexts.All(c => !c.Context.IsAlive))
            {
                return true;
            }

            if (DateTime.UtcNow >= deadline)
            {
                return false;
            }

            Thread.Sleep(10);
        }
    }

    internal void Add(string id, WeakReference context) => _contexts.Add((id, context));

    internal void AddStopError(string id, Exception error) => _stopErrors.Add((id, error));
}
