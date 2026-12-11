using Microsoft.Extensions.DependencyInjection;
using Samples.HostContracts;
using Splicer;

namespace Leaky;

/// <summary>Broken on purpose: subscribes to a static host event and forgets to unsubscribe.</summary>
public sealed class LeakyPlugin : IPlugin
{
    private int _ticks;

    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
    {
    }

    /// <inheritdoc />
    public void OnStarted(IServiceProvider services) => HostEvents.Tick += OnTick;

    /// <inheritdoc />
    public void OnStopping()
    {
        // HostEvents.Tick -= OnTick; is missing on purpose.
    }

    private void OnTick() => _ticks++;
}
