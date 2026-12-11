using Samples.HostContracts;
using Splicer;

namespace Leaky;

/// <summary>Broken on purpose: subscribes to the static host event and forgets to unsubscribe in Stop().</summary>
public sealed class LeakyPlugin : IPlugin
{
    private int _ticks;

    public void Start(IPluginContext context) => HostEvents.Tick += OnTick;
    public void Stop() { /* HostEvents.Tick -= OnTick; missing on purpose */ }

    private void OnTick() => _ticks++;
}
