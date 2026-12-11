using Microsoft.Extensions.DependencyInjection;
using Smoke.Greeter.Contracts;
using Splicer;

namespace Smoke.Greeter;

/// <summary>Registers the greeter service.</summary>
public sealed class GreeterPlugin : IPlugin
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
        => services.AddSingleton<IGreeter, GreeterService>();
}
