using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using EByte.Splicer.Loading;

namespace EByte.Splicer.Diagnostics;

/// <summary>
/// Finds out why an unloaded plug-in is still in memory by searching everything that is certainly
/// alive (shared static fields, timers, the thread pool, process-wide events, host services, live
/// plug-ins and the host itself) for references into the plug-in's load context.
/// </summary>
/// <param name="sharedAssemblies">Assembly names shared by host and plug-ins.</param>
/// <param name="hostServiceProvider">The host's service provider, if any.</param>
/// <param name="livePlugins">Returns the plug-ins that are currently loaded.</param>
/// <param name="host">The plug-in host; searched last, a hit there is a bug in Splicer.</param>
/// <param name="internals">Splicer objects that every plug-in's container can reach, such as the extension registry.</param>
internal sealed class LeakDetector(
    IReadOnlySet<string> sharedAssemblies,
    IServiceProvider? hostServiceProvider,
    Func<List<LoadedPlugin>> livePlugins,
    object host,
    params object[] internals)
{
    private const int MaxObjects = 2_000_000;
    private const int MaxCauses = 10;

    /// <summary>Searches for the references that keep a load context alive.</summary>
    /// <param name="pluginKey">The plug-in key.</param>
    /// <param name="contextWeakReference">A weak reference to the plug-in's load context.</param>
    /// <returns>The report, or null if the load context has been collected in the meantime.</returns>
    // NoInlining: the strong reference to the load context must not outlive this call.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public LeakReport? Diagnose(string pluginKey, WeakReference contextWeakReference)
    {
        if (contextWeakReference.Target is not AssemblyLoadContext assemblyLoadContext)
        {
            return null;
        }

        var objectGraphWalker = new ObjectGraphWalker(assemblyLoadContext, MaxObjects, [host, .. internals]);
        var causes = new List<LeakCause>();
        foreach (var graphRoot in Roots())
        {
            causes.AddRange(objectGraphWalker.Walk(graphRoot).Select(h => Explain(h, pluginKey)));
            if (causes.Count >= MaxCauses || objectGraphWalker.BudgetExceeded)
            {
                break;
            }
        }

        var distinct = causes.DistinctBy(c => c.Description).Take(MaxCauses).ToList();
        return new LeakReport(pluginKey, distinct, IsComplete: !objectGraphWalker.BudgetExceeded);
    }

    private IEnumerable<GraphRoot> Roots()
    {
        var roots = LeakRoots.Meters().Concat(LeakRoots.SharedStatics(sharedAssemblies)).Concat(LeakRoots.Framework());

        // Host services before live plug-ins: every plug-in container also holds the exposed host
        // singletons, so a leak through a host service would otherwise be blamed on a plug-in.
        if (hostServiceProvider is not null)
        {
            roots = roots.Append(new GraphRoot("host services", LeakKind.HostService, hostServiceProvider));
        }

        return roots
            .Concat(livePlugins().SelectMany(LeakRoots.LivePlugin))
            .Append(new GraphRoot("the plug-in host", LeakKind.Splicer, host));
    }

    private static LeakCause Explain(GraphHit graphHit, string pluginKey)
    {
        if (graphHit.EventName is not null)
        {
            return new LeakCause(
                LeakKind.EventHandler,
                $"The event {graphHit.EventName} still has the handler {graphHit.Target}. Remove it in IPlugin.OnStopping.",
                graphHit.Path);
        }

        if (graphHit.ViaTimer || graphHit.Kind == LeakKind.Timer)
        {
            return new LeakCause(LeakKind.Timer, $"A timer still references {graphHit.Target}. Dispose the timer in IPlugin.OnStopping.", graphHit.Path);
        }

        var description = graphHit.Kind switch
        {
            LeakKind.ThreadPoolWorkItem => $"A queued work item or task still references {graphHit.Target}. Cancel it in IPlugin.OnStopping.",
            LeakKind.Meter => $"{graphHit.Root} still references plug-in '{pluginKey}' through {graphHit.Target}; " +
                              "dispose it in IPlugin.OnStopping or keep SplicerOptions.DisposePluginMeters on.",
            LeakKind.TelemetryListener => $"The {graphHit.Root} still references {graphHit.Target}. Dispose the plug-in's " +
                                          "ActivityListener, MeterListener, ActivitySource or DiagnosticListener subscription in IPlugin.OnStopping.",
            LeakKind.HostService => $"A host service still references {graphHit.Target}.",
            LeakKind.OtherPlugin => $"The loaded plug-in '{graphHit.PluginKey}' still references {graphHit.Target}. " +
                                    "It should drop such references when IExtensions<T>.Changed reports Removed.",
            LeakKind.Splicer => $"Splicer itself still references {graphHit.Target}. This is a bug in Splicer.",
            _ => $"The {graphHit.Root} still references {graphHit.Target}.",
        };
        return new LeakCause(graphHit.Kind, description, graphHit.Path);
    }
}
