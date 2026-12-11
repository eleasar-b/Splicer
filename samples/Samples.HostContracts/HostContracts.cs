namespace Samples.HostContracts;

/// <summary>A service the host can get from plug-ins. Lives in the default context (shared).</summary>
public interface ICommand
{
    string Execute(string input);
}

/// <summary>A service the host registers and plug-ins inject.</summary>
public interface IGreetingPhrase
{
    string Phrase { get; }
}

/// <summary>A static host event. A plug-in that subscribes here and never unsubscribes blocks unloading.</summary>
public static class HostEvents
{
    public static event Action? Tick;
    public static void RaiseTick() => Tick?.Invoke();

    private static int s_disposed;

    /// <summary>How many plug-in services have been disposed. Lets tests observe container disposal.</summary>
    public static int DisposedServices => Volatile.Read(ref s_disposed);
    public static void ReportDisposed() => Interlocked.Increment(ref s_disposed);
}
