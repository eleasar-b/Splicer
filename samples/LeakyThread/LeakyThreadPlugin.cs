using Microsoft.Extensions.DependencyInjection;
using Samples.HostContracts;
using Splicer;

namespace LeakyThread;

/// <summary>Broken on purpose: starts a thread and does not stop it in <see cref="OnStopping"/>.</summary>
public sealed class LeakyThreadPlugin : IPlugin
{
    private int _rounds;

    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
    {
    }

    /// <inheritdoc />
    public void OnStarted(IServiceProvider services) => new Thread(Run) { IsBackground = true }.Start();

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
