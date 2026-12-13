using System.Runtime.CompilerServices;
using EByte.Splicer.Diagnostics;
using EByte.Splicer.Samples.HostContracts;
using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer.Tests;

/// <summary>Tests that <see cref="UnloadResult.DiagnoseLeaks"/> explains why a plug-in stays in memory.</summary>
[Collection(SerialTests.Name)]
public sealed class LeakDiagnosticsTests
{
    /// <summary>A forgotten handler on a static host event is reported with the event and the handler.</summary>
    [Fact]
    public void Static_event_handler_is_reported()
    {
        try
        {
            var (unloadResult, leakReport) = UnloadLeaking("Leaky");

            var leakCause = Assert.Single(leakReport.Causes);
            Assert.Equal(LeakKind.EventHandler, leakCause.Kind);
            Assert.Contains("Samples.HostContracts.HostEvents.Tick", leakCause.Description, StringComparison.Ordinal);
            Assert.Contains("Leaky.LeakyPlugin.OnTick", leakCause.Description, StringComparison.Ordinal);

            HostEvents.ClearTick();
            Assert.True(unloadResult.WaitForCollection(TestHost.CollectionTimeout), "The diagnosis itself must not keep the plug-in alive.");
        }
        finally
        {
            HostEvents.ClearTick();
        }
    }

    /// <summary>A timer that is not disposed is reported as a timer.</summary>
    [Fact]
    public void Running_timer_is_reported()
    {
        HostEvents.ResetLeaks();
        try
        {
            var (unloadResult, leakReport) = UnloadLeaking("LeakyTimer");

            Assert.Contains(leakReport.Causes, c => c.Kind == LeakKind.Timer && c.Description.Contains("LeakyTimer.LeakyTimerPlugin", StringComparison.Ordinal));

            HostEvents.ReleaseLeaks();
            Assert.True(unloadResult.WaitForCollection(TestHost.CollectionTimeout));
        }
        finally
        {
            HostEvents.ReleaseLeaks();
        }
    }

    /// <summary>A running thread cannot be seen in-process; the report says so instead of guessing.</summary>
    [Fact]
    public void Running_thread_gets_an_explanation()
    {
        HostEvents.ResetLeaks();
        try
        {
            var (unloadResult, leakReport) = UnloadLeaking("LeakyThread");

            Assert.Empty(leakReport.Causes);
            Assert.Contains("thread", leakReport.Summary, StringComparison.Ordinal);

            HostEvents.ReleaseLeaks();
            Assert.True(unloadResult.WaitForCollection(TestHost.CollectionTimeout));
        }
        finally
        {
            HostEvents.ReleaseLeaks();
        }
    }

    /// <summary>A live plug-in that keeps implementations of an unloaded plug-in is named.</summary>
    [Fact]
    public void Other_plugin_keeping_an_extension_is_reported()
    {
        using var pluginSandbox = new PluginSandbox("Formatting", "Pipeline", "UpperCase");
        using var pluginHost = TestHost.Create();
        pluginHost.LoadAll(pluginSandbox.Root);
        KeepFormatters(pluginHost, keep: true);

        var unloadResult = pluginHost.Unload("UpperCase");
        Assert.False(unloadResult.WaitForCollection(TimeSpan.FromSeconds(1)));
        var leakReport = Assert.Single(unloadResult.DiagnoseLeaks());

        var leakCause = Assert.Single(leakReport.Causes);
        Assert.Equal(LeakKind.OtherPlugin, leakCause.Kind);
        Assert.Contains("'Pipeline'", leakCause.Description, StringComparison.Ordinal);
        Assert.Contains("UpperCase.UpperCaseFormatter", leakCause.Path, StringComparison.Ordinal);

        KeepFormatters(pluginHost, keep: false);
        Assert.True(unloadResult.WaitForCollection(TestHost.CollectionTimeout));
    }

    /// <summary>A host service holding a plug-in object is reported as such, not as one of the live plug-ins.</summary>
    [Fact]
    public void Host_service_keeping_a_plugin_object_is_reported()
    {
        var leakHolder = new LeakHolder();
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var serviceProvider = TestHost.CreateProvider(
            s => s.AddSingleton<IGreetingPhrase>(new GreetingPhrase("Hello")).AddSingleton(leakHolder),
            o => o.ExposeHostService<LeakHolder>());
        var pluginHost = serviceProvider.GetRequiredService<PluginHost>();
        pluginHost.LoadAll(pluginSandbox.Root);
        KeepCommand(pluginHost, leakHolder);

        var unloadResult = pluginHost.Unload("Shouter");
        Assert.False(unloadResult.WaitForCollection(TimeSpan.FromSeconds(1)));
        var leakReport = Assert.Single(unloadResult.DiagnoseLeaks());

        Assert.Contains(leakReport.Causes, c => c.Kind == LeakKind.HostService);
        Assert.DoesNotContain(leakReport.Causes, c => c.Kind == LeakKind.OtherPlugin);
        leakHolder.Items.Clear();
        Assert.True(unloadResult.WaitForCollection(TestHost.CollectionTimeout));
    }

    /// <summary>Nothing to report once everything has been collected.</summary>
    [Fact]
    public void Clean_unload_has_no_reports()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var pluginHost = TestHost.Create();
        pluginHost.LoadAll(pluginSandbox.Root);

        var unloadResult = pluginHost.Unload("Greeter");

        Assert.True(unloadResult.WaitForCollection(TestHost.CollectionTimeout));
        Assert.Empty(unloadResult.DiagnoseLeaks());
    }

    private static (UnloadResult Result, LeakReport Report) UnloadLeaking(string plugin)
    {
        using var pluginSandbox = new PluginSandbox(plugin);
        using var pluginHost = TestHost.Create();
        pluginHost.Load(pluginSandbox[plugin]);

        var unloadResult = pluginHost.Unload(plugin);
        Assert.False(unloadResult.WaitForCollection(TimeSpan.FromSeconds(1)));
        var leakReport = Assert.Single(unloadResult.DiagnoseLeaks());
        Assert.Equal(plugin, leakReport.PluginKey);
        Assert.True(leakReport.IsComplete, leakReport.ToString());
        return (unloadResult, leakReport);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void KeepCommand(PluginHost pluginHost, LeakHolder leakHolder)
    {
        leakHolder.Items.Add(pluginHost.GetService<ICommand>()!);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void KeepFormatters(PluginHost pluginHost, bool keep)
    {
        var pipeline = pluginHost.GetService<IPipeline>()!;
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
