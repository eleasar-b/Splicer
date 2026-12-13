using EByte.Splicer;
using EByte.Splicer.Samples.HostContracts;
using Microsoft.Extensions.DependencyInjection;

[assembly: SplicerPlugin("af10e799-1ea7-466c-b240-347263b96a97", "Faulty")]

namespace EByte.Splicer.Samples.Faulty;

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
    public override void OnStarted(IServiceProvider serviceProvider)
    {
        FaultSwitches.Starting?.Invoke();
        base.OnStarted(serviceProvider);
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
