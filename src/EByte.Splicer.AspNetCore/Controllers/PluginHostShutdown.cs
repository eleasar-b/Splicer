using Microsoft.Extensions.Hosting;

namespace EByte.Splicer.AspNetCore.Controllers;

/// <summary>
/// Unloads all plug-ins when the application stops, before the container disposes the host's
/// singletons. Otherwise a singleton that a plug-in still uses in <see cref="IPlugin.OnStopping"/>,
/// such as the logger factory, may already be disposed.
/// </summary>
/// <param name="pluginHost">The plug-in host.</param>
internal sealed class PluginHostShutdown(PluginHost pluginHost) : IHostedService
{
    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        pluginHost.Dispose();
        return Task.CompletedTask;
    }
}
