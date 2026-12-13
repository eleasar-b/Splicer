namespace EByte.Splicer.Samples.HostContracts;

/// <summary>Static host state used by the samples to demonstrate leaks and disposal.</summary>
public static class HostEvents
{
    private static int _disposed;
    private static volatile bool _leaksReleased;

    /// <summary>A static host event. A plug-in that subscribes here and never unsubscribes blocks unloading.</summary>
    public static event Action? Tick;

    /// <summary>Gets how many plug-in services have been disposed.</summary>
    public static int DisposedServices => Volatile.Read(ref _disposed);

    /// <summary>Raises <see cref="Tick"/>.</summary>
    public static void RaiseTick()
    {
        Tick?.Invoke();
    }

    /// <summary>Called by sample services when they are disposed.</summary>
    public static void ReportDisposed()
    {
        Interlocked.Increment(ref _disposed);
    }

    /// <summary>Gets a value indicating whether the leaking samples should stop their timers and threads.</summary>
    public static bool LeaksReleased => _leaksReleased;

    /// <summary>Tells the leaking samples to stop their timers and threads.</summary>
    public static void ReleaseLeaks()
    {
        _leaksReleased = true;
    }

    /// <summary>Lets the leaking samples run again until <see cref="ReleaseLeaks"/> is called.</summary>
    public static void ResetLeaks()
    {
        _leaksReleased = false;
    }

    /// <summary>Removes all <see cref="Tick"/> subscribers.</summary>
    public static void ClearTick()
    {
        Tick = null;
    }
}
