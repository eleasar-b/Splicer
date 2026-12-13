using System.Diagnostics;
using EByte.Splicer.Diagnostics;
using EByte.Splicer.Samples.HostContracts;

namespace EByte.Splicer.Tests;

/// <summary>
/// Tests that an activity listener the plug-in never disposes is named by <see cref="UnloadResult.DiagnoseLeaks"/>,
/// and that an activity source and a diagnostic listener the plug-in never disposes do not hold it.
/// </summary>
[Collection(SerialTests.Name)]
public sealed class TelemetryListenerTests
{
    private const string SourceName = "EByte.Splicer.Samples.LeakyListener";

    /// <summary>The listener is reported; once it is gone, the undisposed source and diagnostic listener do not keep the plug-in.</summary>
    [Fact]
    public void Undisposed_activity_listener_is_reported()
    {
        HostEvents.ResetLeaks();
        try
        {
            using var pluginSandbox = new PluginSandbox("LeakyListener");
            using var pluginHost = TestHost.Create();
            pluginHost.Load(pluginSandbox["LeakyListener"]);

            var unloadResult = pluginHost.Unload("LeakyListener");
            Assert.False(unloadResult.WaitForCollection(TimeSpan.FromSeconds(1)));
            var leakReport = Assert.Single(unloadResult.DiagnoseLeaks());

            // One cause per callback (ShouldListenTo, Sample, ActivityStopped).
            Assert.NotEmpty(leakReport.Causes);
            Assert.All(leakReport.Causes, c => Assert.Equal(LeakKind.TelemetryListener, c.Kind));
            Assert.Contains(leakReport.Causes, c => c.Description.Contains("ActivitySource", StringComparison.Ordinal)
                                                   && c.Description.Contains("LeakyTelemetry.OnActivityStopped", StringComparison.Ordinal));

            ReleaseListener();
            Assert.True(unloadResult.WaitForCollection(TestHost.CollectionTimeout));
        }
        finally
        {
            ReleaseListener();
        }
    }

    /// <summary>Lets the plug-in's listener dispose itself the next time it sees an activity stop.</summary>
    private static void ReleaseListener()
    {
        HostEvents.ReleaseLeaks();
        using var activitySource = new ActivitySource(SourceName);
        activitySource.StartActivity("Release")?.Stop();
    }
}
