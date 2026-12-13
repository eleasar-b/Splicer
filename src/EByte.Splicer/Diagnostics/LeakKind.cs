namespace EByte.Splicer.Diagnostics;

/// <summary>What keeps an unloaded plug-in in memory.</summary>
public enum LeakKind
{
    /// <summary>An event outside the plug-in still has a handler that points into the plug-in.</summary>
    EventHandler,

    /// <summary>A timer (also <c>Task.Delay</c> or a <c>CancellationTokenSource</c> with a timeout) still calls plug-in code.</summary>
    Timer,

    /// <summary>A queued thread-pool work item or task still references the plug-in.</summary>
    ThreadPoolWorkItem,

    /// <summary>A static field of a shared or framework assembly references the plug-in.</summary>
    StaticField,

    /// <summary>A host service references the plug-in.</summary>
    HostService,

    /// <summary>A plug-in that is still loaded references the unloaded plug-in.</summary>
    OtherPlugin,

    /// <summary>Splicer itself still references the plug-in. This is a bug in Splicer.</summary>
    Splicer,
}
