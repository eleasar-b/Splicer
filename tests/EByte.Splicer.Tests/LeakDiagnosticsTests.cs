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
            var (result, report) = UnloadLeaking("Leaky");

            var cause = Assert.Single(report.Causes);
            Assert.Equal(LeakKind.EventHandler, cause.Kind);
            Assert.Contains("Samples.HostContracts.HostEvents.Tick", cause.Description, StringComparison.Ordinal);
            Assert.Contains("Leaky.LeakyPlugin.OnTick", cause.Description, StringComparison.Ordinal);

            HostEvents.ClearTick();
            Assert.True(result.WaitForCollection(TestHost.CollectionTimeout), "The diagnosis itself must not keep the plug-in alive.");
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
            var (result, report) = UnloadLeaking("LeakyTimer");

            Assert.Contains(report.Causes, c => c.Kind == LeakKind.Timer && c.Description.Contains("LeakyTimer.LeakyTimerPlugin", StringComparison.Ordinal));

            HostEvents.ReleaseLeaks();
            Assert.True(result.WaitForCollection(TestHost.CollectionTimeout));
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
            var (result, report) = UnloadLeaking("LeakyThread");

            Assert.Empty(report.Causes);
            Assert.Contains("thread", report.Summary, StringComparison.Ordinal);

            HostEvents.ReleaseLeaks();
            Assert.True(result.WaitForCollection(TestHost.CollectionTimeout));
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

    /// <summary>A host service holding a plug-in object is reported as such, not as one of the live plug-ins.</summary>
    [Fact]
    public void Host_service_keeping_a_plugin_object_is_reported()
    {
        var holder = new LeakHolder();
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var provider = TestHost.CreateProvider(
            s => s.AddSingleton<IGreetingPhrase>(new GreetingPhrase("Hello")).AddSingleton(holder),
            o => o.ExposeHostService<LeakHolder>());
        var host = provider.GetRequiredService<PluginHost>();
        host.LoadAll(sandbox.Root);
        KeepCommand(host, holder);

        var result = host.Unload("Shouter");
        Assert.False(result.WaitForCollection(TimeSpan.FromSeconds(1)));
        var report = Assert.Single(result.DiagnoseLeaks());

        Assert.Contains(report.Causes, c => c.Kind == LeakKind.HostService);
        Assert.DoesNotContain(report.Causes, c => c.Kind == LeakKind.OtherPlugin);
        holder.Items.Clear();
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
        Assert.Equal(plugin, report.PluginKey);
        Assert.True(report.IsComplete, report.ToString());
        return (result, report);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void KeepCommand(PluginHost host, LeakHolder holder) => holder.Items.Add(host.GetService<ICommand>()!);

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
