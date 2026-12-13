using EByte.Splicer;
using Microsoft.Extensions.DependencyInjection;

[assembly: SplicerPlugin("5b0f3a8e-6c1d-4e7a-9f2b-8d4c1e6a7b90", "LeakyMeter")]

namespace EByte.Splicer.Samples.LeakyMeter;

/// <summary>
/// Broken on purpose, like EF Core: uses <see cref="LeakyMetrics"/>, whose meter is never disposed.
/// Splicer disposes it on unload unless <c>SplicerOptions.DisposePluginMeters</c> is off.
/// </summary>
public sealed class LeakyMeterPlugin : IPlugin
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
    {
    }

    /// <inheritdoc />
    public void OnStarted(IServiceProvider serviceProvider)
    {
        LeakyMetrics.Increment();
    }

    /// <inheritdoc />
    public void OnStopping()
    {
        // LeakyMetrics.Meter.Dispose(); is missing on purpose.
    }
}
