using Microsoft.Extensions.DependencyInjection;
using Samples.HostContracts;
using Splicer;

namespace Shouter;

/// <summary>Offers the host an <see cref="ICommand"/> that is built on the Greeter plug-in.</summary>
public sealed class ShouterPlugin : IPlugin
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
        => services.AddSingleton<ICommand, ShoutCommand>();
}
