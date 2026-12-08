namespace Samples.HostContracts;

/// <summary>Ein Service, den der Host bei Plug-ins abrufen kann. Liegt im Default-Kontext (geteilt).</summary>
public interface ICommand
{
    string Execute(string input);
}

/// <summary>Ein statisches Host-Event. Wer sich hier anmeldet und nicht abmeldet, blockiert das Entladen.</summary>
public static class HostEvents
{
    public static event Action? Tick;
    public static void RaiseTick() => Tick?.Invoke();
    public static int SubscriberCount => Tick?.GetInvocationList().Length ?? 0;
}
