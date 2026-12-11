using System.Runtime.CompilerServices;
using Samples.HostContracts;
using Splicer.Diagnostics;

namespace Splicer.Tests;

/// <summary>Tests that <see cref="UnloadResult.DiagnoseLeaks"/> explains why a plug-in stays in memory.</summary>
[Collection(SerialTests.Name)]
public sealed class LeakDiagnosticsTests
{
    /// <summary>A forgotten handler on a static host event is reported with the event and the handler.</summary>
    [Fact]
    public void Static_event_handler_is_reported()
    {
        var (result, report) = UnloadLeaking("Leaky");

        var cause = Assert.Single(report.Causes);
        Assert.Equal(LeakKind.EventHandler, cause.Kind);
        Assert.Contains("Samples.HostContracts.HostEvents.Tick", cause.Description, StringComparison.Ordinal);
        Assert.Contains("Leaky.LeakyPlugin.OnTick", cause.Description, StringComparison.Ordinal);

        HostEvents.ClearTick();
        Assert.True(result.WaitForCollection(TestHost.CollectionTimeout), "The diagnosis itself must not keep the plug-in alive.");
    }

    /// <summary>A timer that is not disposed is reported as a timer.</summary>
    [Fact]
    public void Running_timer_is_reported()
    {
        HostEvents.ResetLeaks();
        var (result, report) = UnloadLeaking("LeakyTimer");

        Assert.Contains(report.Causes, c => c.Kind == LeakKind.Timer && c.Description.Contains("LeakyTimer.LeakyTimerPlugin", StringComparison.Ordinal));

        HostEvents.ReleaseLeaks();
        Assert.True(result.WaitForCollection(TestHost.CollectionTimeout));
    }

    /// <summary>A running thread cannot be seen in-process; the report says so instead of guessing.</summary>
    [Fact]
    public void Running_thread_gets_an_explanation()
    {
        HostEvents.ResetLeaks();
        var (result, report) = UnloadLeaking("LeakyThread");

        Assert.Empty(report.Causes);
        Assert.Contains("thread", report.Summary, StringComparison.Ordinal);

        HostEvents.ReleaseLeaks();
        Assert.True(result.WaitForCollection(TestHost.CollectionTimeout));
    }

    /// <summary>A live plug-in that keeps implementations of an unloaded plug-in is named.</summary>
    [Fact]
    public void Other_plugin_keeping_an_extension_is_reported()
    {
        using var sandbox = new PluginSandbox("Formatting", "Pipeline", "UpperCase");
        using var host = TestHost.Create();
        host.LoadAll(sandbox.Root);
        KeepFormatters(host, keep: true);

        var result = host.Unload("UpperCase");
        Assert.False(result.WaitForCollection(TimeSpan.FromSeconds(1)));
        var report = Assert.Single(result.DiagnoseLeaks());

        var cause = Assert.Single(report.Causes);
        Assert.Equal(LeakKind.OtherPlugin, cause.Kind);
        Assert.Contains("'Pipeline'", cause.Description, StringComparison.Ordinal);
        Assert.Contains("UpperCase.UpperCaseFormatter", cause.Path, StringComparison.Ordinal);

        KeepFormatters(host, keep: false);
        Assert.True(result.WaitForCollection(TestHost.CollectionTimeout));
    }

    /// <summary>Nothing to report once everything has been collected.</summary>
    [Fact]
    public void Clean_unload_has_no_reports()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = TestHost.Create();
        host.LoadAll(sandbox.Root);

        var result = host.Unload("Greeter");

        Assert.True(result.WaitForCollection(TestHost.CollectionTimeout));
        Assert.Empty(result.DiagnoseLeaks());
    }

    private static (UnloadResult Result, LeakReport Report) UnloadLeaking(string plugin)
    {
        using var sandbox = new PluginSandbox(plugin);
        using var host = TestHost.Create();
        host.Load(sandbox[plugin]);

        var result = host.Unload(plugin);
        Assert.False(result.WaitForCollection(TimeSpan.FromSeconds(1)));
        var report = Assert.Single(result.DiagnoseLeaks());
        Assert.Equal(plugin, report.PluginId);
        Assert.True(report.IsComplete, report.ToString());
        return (result, report);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void KeepFormatters(PluginHost host, bool keep)
    {
        var pipeline = host.GetService<IPipeline>()!;
        if (keep)
        {
            pipeline.KeepFormatters();
        }
        else
        {
            pipeline.ForgetFormatters();
        }
    }
}
