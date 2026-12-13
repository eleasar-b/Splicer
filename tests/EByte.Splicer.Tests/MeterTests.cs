using System.Diagnostics.Metrics;
using System.Runtime.CompilerServices;
using EByte.Splicer.Diagnostics;
using EByte.Splicer.Telemetry;
using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer.Tests;

/// <summary>
/// Tests that a meter the plug-in never disposes (EF Core has one) does not keep the plug-in in
/// memory: Splicer disposes it on unload, or <see cref="UnloadResult.DiagnoseLeaks"/> names it.
/// </summary>
[Collection(SerialTests.Name)]
public sealed class MeterTests
{
    private const string MeterName = "EByte.Splicer.Samples.LeakyMeter";
    private const string PluginCounterName = "leaky.count";

    /// <summary>
    /// Splicer reads the callback of an observable instrument from a private field. If a new .NET
    /// version moves it, this test fails here instead of plug-ins leaking silently.
    /// </summary>
    [Fact]
    public void Instrument_callbacks_can_be_read()
    {
        Assert.True(PluginMeters.CanReadCallbacks);
    }

    /// <summary>With the default options the plug-in's meter is disposed and the plug-in is collected.</summary>
    [Fact]
    public void Plugin_meter_is_disposed_on_unload()
    {
        using var pluginSandbox = new PluginSandbox("LeakyMeter");
        using var pluginHost = TestHost.Create();
        pluginHost.Load(pluginSandbox["LeakyMeter"]);
        Assert.True(PluginMeterExists());

        var unloadResult = pluginHost.Unload("LeakyMeter");

        Assert.True(unloadResult.WaitForCollection(TestHost.CollectionTimeout));
        Assert.False(PluginMeterExists());
    }

    /// <summary>With <see cref="SplicerOptions.DisposePluginMeters"/> off the meter keeps the plug-in, and the diagnosis names it.</summary>
    [Fact]
    public void Undisposed_plugin_meter_is_reported()
    {
        try
        {
            using var pluginSandbox = new PluginSandbox("LeakyMeter");
            using var serviceProvider = TestHost.CreateProvider(_ => { }, o => o.DisposePluginMeters = false);
            var pluginHost = serviceProvider.GetRequiredService<PluginHost>();
            pluginHost.Load(pluginSandbox["LeakyMeter"]);

            var unloadResult = pluginHost.Unload("LeakyMeter");
            Assert.False(unloadResult.WaitForCollection(TimeSpan.FromSeconds(1)));
            var leakReport = Assert.Single(unloadResult.DiagnoseLeaks());

            var leakCause = Assert.Single(leakReport.Causes);
            Assert.Equal(LeakKind.Meter, leakCause.Kind);
            Assert.StartsWith($"Meter '{MeterName}' still references plug-in 'LeakyMeter'", leakCause.Description, StringComparison.Ordinal);
            Assert.Contains("SplicerOptions.DisposePluginMeters", leakCause.Description, StringComparison.Ordinal);

            DisposePluginMeter();
            Assert.True(unloadResult.WaitForCollection(TestHost.CollectionTimeout));
        }
        finally
        {
            DisposePluginMeter();
        }
    }

    /// <summary>A host meter with the same name as the plug-in's is not the plug-in's and stays.</summary>
    [Fact]
    public void Host_meter_with_the_same_name_survives_the_unload()
    {
        long hostCount = 0;
        using var hostMeter = new Meter(MeterName);
        hostMeter.CreateObservableCounter("host.count", () => hostCount);
        using var pluginSandbox = new PluginSandbox("LeakyMeter");
        using var pluginHost = TestHost.Create();
        pluginHost.Load(pluginSandbox["LeakyMeter"]);

        var unloadResult = pluginHost.Unload("LeakyMeter");

        Assert.True(unloadResult.WaitForCollection(TestHost.CollectionTimeout));
        Assert.True(PluginMeters.Published().ContainsKey(hostMeter));
        Assert.False(PluginMeterExists(), "The plug-in's meter must be disposed.");
    }

    /// <summary>Tells whether the plug-in's meter (the one with the sample's counter) is still published.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool PluginMeterExists()
    {
        return PluginMeters.Published().Values.Any(IsPluginMeter);
    }

    /// <summary>Disposes the plug-in's meter, as the plug-in should have done.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void DisposePluginMeter()
    {
        foreach (var meter in PluginMeters.Published().Where(m => IsPluginMeter(m.Value)).Select(m => m.Key))
        {
            meter.Dispose();
        }
    }

    private static bool IsPluginMeter(List<Instrument> instruments)
    {
        return instruments.Any(i => i.Name == PluginCounterName);
    }
}
