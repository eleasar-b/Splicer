namespace Samples.HostContracts;

/// <summary>Static host state used by the samples to demonstrate leaks and disposal.</summary>
public static class HostEvents
{
    private static int s_disposed;

    /// <summary>A static host event. A plug-in that subscribes here and never unsubscribes blocks unloading.</summary>
    public static event Action? Tick;

    /// <summary>Gets how many plug-in services have been disposed.</summary>
    public static int DisposedServices => Volatile.Read(ref s_disposed);

    /// <summary>Raises <see cref="Tick"/>.</summary>
    public static void RaiseTick() => Tick?.Invoke();

    /// <summary>Called by sample services when they are disposed.</summary>
    public static void ReportDisposed() => Interlocked.Increment(ref s_disposed);

    /// <summary>Removes all <see cref="Tick"/> subscribers.</summary>
    public static void ClearTick() => Tick = null;
}
