using Microsoft.Extensions.DependencyInjection;
using Samples.HostContracts;
using Splicer;

[assembly: SplicerPlugin("af10e799-1ea7-466c-b240-347263b96a97", "Faulty")]

namespace Faulty;

/// <summary>Fails where <see cref="FaultSwitches"/> says, and registers a service that can only be disposed asynchronously.</summary>
public sealed class FaultyPlugin : PluginBase<AsyncOnlyService>
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);
        services.AddSingleton<ICommand, FaultyCommand>();
    }

    /// <inheritdoc />
    public override void OnStarted(IServiceProvider services)
    {
        FaultSwitches.Starting?.Invoke();
        base.OnStarted(services);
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
