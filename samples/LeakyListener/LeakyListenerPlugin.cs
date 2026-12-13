using EByte.Splicer;
using Microsoft.Extensions.DependencyInjection;

[assembly: SplicerPlugin("9c4e2b7a-1f3d-4a6e-b8c5-2d7f0e9a3b61", "LeakyListener")]

namespace EByte.Splicer.Samples.LeakyListener;

/// <summary>Broken on purpose: <see cref="LeakyTelemetry"/> registers an activity listener that is never disposed.</summary>
public sealed class LeakyListenerPlugin : IPlugin
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
    {
    }

    /// <inheritdoc />
    public void OnStarted(IServiceProvider serviceProvider)
    {
        LeakyTelemetry.Start();
    }

    /// <inheritdoc />
    public void OnStopping()
    {
        // LeakyTelemetry.Stop(); is missing on purpose.
    }
}
