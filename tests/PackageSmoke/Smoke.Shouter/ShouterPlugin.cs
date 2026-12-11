using Microsoft.Extensions.DependencyInjection;
using Smoke.HostContracts;
using Splicer;

namespace Smoke.Shouter;

/// <summary>Registers the shout command.</summary>
public sealed class ShouterPlugin : IPlugin
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
        => services.AddSingleton<ICommand, ShoutCommand>();
}
