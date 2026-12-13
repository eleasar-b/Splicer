using EByte.Splicer;
using EByte.Splicer.Samples.HostContracts;
using Microsoft.Extensions.DependencyInjection;

[assembly: SplicerPlugin("cf6e839c-3b1f-4a62-ac16-8301eca0012e", "Leaky")]

namespace EByte.Splicer.Samples.Leaky;

/// <summary>Broken on purpose: subscribes to a static host event and forgets to unsubscribe.</summary>
public sealed class LeakyPlugin : IPlugin
{
    private int _ticks;

    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
    {
    }

    /// <inheritdoc />
    public void OnStarted(IServiceProvider serviceProvider)
    {
        HostEvents.Tick += OnTick;
    }

    /// <inheritdoc />
    public void OnStopping()
    {
        // HostEvents.Tick -= OnTick; is missing on purpose.
    }

    private void OnTick()
    {
        _ticks++;
    }
}
