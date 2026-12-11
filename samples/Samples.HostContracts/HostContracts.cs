namespace Samples.HostContracts;

/// <summary>A service the host can get from plug-ins. Lives in the default context (shared).</summary>
public interface ICommand
{
    string Execute(string input);
}

/// <summary>A static host event. A plug-in that subscribes here and never unsubscribes blocks unloading.</summary>
public static class HostEvents
{
    public static event Action? Tick;
    public static void RaiseTick() => Tick?.Invoke();
    public static int SubscriberCount => Tick?.GetInvocationList().Length ?? 0;
}
