using EByte.Splicer;
using EByte.Splicer.Smoke.HostContracts;
using Microsoft.Extensions.DependencyInjection;

[assembly: SplicerPlugin("6a057fc5-e1eb-479a-a8e0-bec30cb9945c", "Smoke.Shouter")]

namespace EByte.Splicer.Smoke.Shouter;

/// <summary>Registers the shout command.</summary>
public sealed class ShouterPlugin : IPlugin
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<ICommand, ShoutCommand>();
    }
}
