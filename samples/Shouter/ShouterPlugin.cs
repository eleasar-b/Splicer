using Microsoft.Extensions.DependencyInjection;
using Samples.HostContracts;
using Splicer;

[assembly: SplicerPlugin("13ee6f73-45e2-4bd5-8ec5-f951b9936c58", "Shouter")]

namespace Shouter;

/// <summary>Offers the host an <see cref="ICommand"/> that is built on the Greeter plug-in.</summary>
public sealed class ShouterPlugin : IPlugin
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
        => services.AddSingleton<ICommand, ShoutCommand>();
}
