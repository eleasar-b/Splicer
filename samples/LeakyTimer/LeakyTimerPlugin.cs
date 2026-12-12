using Microsoft.Extensions.DependencyInjection;
using Samples.HostContracts;
using Splicer;

[assembly: SplicerPlugin("270e7e2c-f9a5-4379-b443-925b45be842b", "LeakyTimer")]

namespace LeakyTimer;

/// <summary>Broken on purpose: starts a timer and does not dispose it in <see cref="OnStopping"/>.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "The missing disposal is the point of this sample.")]
public sealed class LeakyTimerPlugin : IPlugin
{
    private Timer? _timer;
    private int _ticks;

    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
    {
    }

    /// <inheritdoc />
    public void OnStarted(IServiceProvider services) => _timer = new Timer(OnTick, null, 0, 20);

    /// <inheritdoc />
    public void OnStopping()
    {
        // _timer.Dispose(); is missing on purpose.
    }

    private void OnTick(object? state)
    {
        _ticks++;
        if (HostEvents.LeaksReleased)
        {
            _timer?.Dispose();
        }
    }
}
