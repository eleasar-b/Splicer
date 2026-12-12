using Microsoft.Extensions.DependencyInjection;
using Smoke.Greeter.Contracts;
using Splicer;

[assembly: SplicerPlugin("d8dcc066-9ce4-48dc-924e-773effe0280f", "Smoke.Greeter")]

namespace Smoke.Greeter;

/// <summary>Registers the greeter service.</summary>
public sealed class GreeterPlugin : IPlugin
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
        => services.AddSingleton<IGreeter, GreeterService>();
}
