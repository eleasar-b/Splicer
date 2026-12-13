using System.Diagnostics;
using EByte.Splicer.Samples.HostContracts;

namespace EByte.Splicer.Samples.LeakyListener;

/// <summary>
/// Telemetry that the plug-in never disposes. The activity listener keeps the plug-in in memory,
/// because the runtime keeps every listener until it is disposed. The activity source and the
/// diagnostic listener do not: they hold no plug-in code.
/// </summary>
internal static class LeakyTelemetry
{
    /// <summary>The name of the activity source and the diagnostic listener.</summary>
    public const string Name = "EByte.Splicer.Samples.LeakyListener";

    private static readonly ActivitySource _activitySource = new(Name);
    private static readonly DiagnosticListener _diagnosticListener = new(Name);
    private static ActivityListener? _activityListener;

    /// <summary>Registers the activity listener.</summary>
    public static void Start()
    {
        _activityListener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == Name,
            Sample = (ref _) => ActivitySamplingResult.AllData,
            ActivityStopped = OnActivityStopped,
        };
        ActivitySource.AddActivityListener(_activityListener);
        _diagnosticListener.Write("Started", null);
        using var activity = _activitySource.StartActivity("Start");
    }

    private static void OnActivityStopped(Activity activity)
    {
        // Lets the tests end the leak: they stop an activity of this source after HostEvents.ReleaseLeaks.
        if (HostEvents.LeaksReleased)
        {
            _activityListener?.Dispose();
        }
    }
}
