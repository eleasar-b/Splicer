using EByte.Splicer;
using EByte.Splicer.Samples.HostContracts;
using Microsoft.Extensions.DependencyInjection;

[assembly: SplicerPlugin("c8d96414-bbfc-41f7-91fc-15d686fe027a", "LeakyThread")]

namespace EByte.Splicer.Samples.LeakyThread;

/// <summary>Broken on purpose: starts a thread and does not stop it in <see cref="OnStopping"/>.</summary>
public sealed class LeakyThreadPlugin : IPlugin
{
    private int _rounds;

    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
    {
    }

    /// <inheritdoc />
    public void OnStarted(IServiceProvider serviceProvider)
    {
        new Thread(Run) { IsBackground = true }.Start();
    }

    /// <inheritdoc />
    public void OnStopping()
    {
        // Signalling the thread to stop is missing on purpose.
    }

    private void Run()
    {
        while (!HostEvents.LeaksReleased)
        {
            _rounds++;
            Thread.Sleep(10);
        }
    }
}
