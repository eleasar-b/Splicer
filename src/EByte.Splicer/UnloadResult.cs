using EByte.Splicer.Diagnostics;

namespace EByte.Splicer;

/// <summary>Result of <see cref="PluginHost.Unload"/>.</summary>
public sealed class UnloadResult
{
    private readonly List<(string Key, WeakReference Context)> _contexts = [];
    private readonly List<PluginError> _stopErrors = [];

    private readonly LeakDetector _leakDetector;

    internal UnloadResult(LeakDetector leakDetector)
    {
        _leakDetector = leakDetector;
    }

    /// <summary>Gets the unloaded plug-ins in unload order (dependents first).</summary>
    public IReadOnlyList<string> UnloadedPlugins => _contexts.Select(c => c.Key).ToList();

    /// <summary>
    /// Gets the errors that occurred while the plug-ins were stopped: exceptions thrown in
    /// <see cref="IPlugin.OnStopping"/>, while their services were disposed, or by event handlers.
    /// The plug-ins were unloaded anyway. The errors are detached copies, so holding this result
    /// does not keep the plug-ins in memory.
    /// </summary>
    public IReadOnlyList<PluginError> StopErrors => _stopErrors;

    /// <summary>Gets the plug-ins whose load context is still in memory.</summary>
    public IReadOnlyList<string> StillAlive => _contexts.Where(c => c.Context.IsAlive).Select(c => c.Key).ToList();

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

    /// <summary>
    /// Explains why plug-ins are still in memory: searches shared static fields, events, timers, the
    /// thread pool, host services and the plug-ins that are still loaded for references into each
    /// plug-in in <see cref="StillAlive"/>. Call it after <see cref="WaitForCollection"/> returned
    /// false. The search can take a moment in large applications; it is meant for diagnostics.
    /// </summary>
    /// <remarks>
    /// Reading static fields runs the static constructors of types that were not initialized yet. The
    /// search cannot see thread-static fields, <c>ConditionalWeakTable</c> entries, static fields of
    /// closed generic types, GC handles or references from running threads; the report's summary
    /// mentions them when no cause was found.
    /// </remarks>
    /// <returns>One report per plug-in that is still in memory.</returns>
    public IReadOnlyList<LeakReport> DiagnoseLeaks()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        return _contexts
            .Select(c => _leakDetector.Diagnose(c.Key, c.Context))
            .OfType<LeakReport>()
            .ToList();
    }

    internal void Add(string key, WeakReference contextWeakReference)
    {
        _contexts.Add((key, contextWeakReference));
    }

    internal void AddStopError(string key, Exception exception)
    {
        _stopErrors.Add(PluginError.From(key, exception));
    }
}
