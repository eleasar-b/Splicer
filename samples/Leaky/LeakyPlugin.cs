using Samples.HostContracts;
using Splicer;

namespace Leaky;

/// <summary>Absichtlich fehlerhaft: meldet sich am statischen Host-Event an und vergisst die Abmeldung in Stop().</summary>
public sealed class LeakyPlugin : IPlugin
{
    private int _ticks;

    public void Start(IPluginContext context) => HostEvents.Tick += OnTick;
    public void Stop() { /* HostEvents.Tick -= OnTick; fehlt absichtlich */ }

    private void OnTick() => _ticks++;
}
