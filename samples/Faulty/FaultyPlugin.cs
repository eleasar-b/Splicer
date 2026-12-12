using Microsoft.Extensions.DependencyInjection;
using Samples.HostContracts;

namespace Faulty;

/// <summary>Fails where <see cref="FaultSwitches"/> says, and registers a service that can only be disposed asynchronously.</summary>
public sealed class FaultyPlugin : PluginBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services) => services.AddSingleton<AsyncOnlyService>();

    /// <inheritdoc />
    public override void OnStarted(IServiceProvider services)
    {
        services.GetRequiredService<AsyncOnlyService>();
        if (FaultSwitches.ThrowOnStarted)
        {
            throw new InvalidOperationException("Faulty failed to start.");
        }
    }

    /// <inheritdoc />
    public override void OnStopping()
    {
        FaultSwitches.ReportStopped();
        if (FaultSwitches.ThrowOnStopping)
        {
            throw new InvalidOperationException("Faulty failed to stop.");
        }
    }
}
