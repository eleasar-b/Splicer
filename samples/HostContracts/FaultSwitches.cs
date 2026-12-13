namespace EByte.Splicer.Samples.HostContracts;

/// <summary>Tells the Faulty sample where to fail, so tests can check how the host copes.</summary>
public static class FaultSwitches
{
    /// <summary>Gets or sets a value indicating whether the plug-in throws in <c>IPlugin.OnStarted</c>.</summary>
    public static bool ThrowOnStarted { get; set; }

    /// <summary>Gets or sets a value indicating whether the plug-in throws in <c>IPlugin.OnStopping</c>.</summary>
    public static bool ThrowOnStopping { get; set; }

    /// <summary>Gets or sets code the plug-in runs at the start of <c>IPlugin.OnStarted</c>, or null.</summary>
    public static Action? Starting { get; set; }

    /// <summary>Gets how often the plug-in's <c>OnStopping</c> has been called.</summary>
    public static int Stopped { get; private set; }

    /// <summary>Called by the plug-in in <c>OnStopping</c>.</summary>
    public static void ReportStopped()
    {
        Stopped++;
    }

    /// <summary>Turns all faults off.</summary>
    public static void Reset()
    {
        ThrowOnStarted = false;
        ThrowOnStopping = false;
        Starting = null;
        Stopped = 0;
    }
}
