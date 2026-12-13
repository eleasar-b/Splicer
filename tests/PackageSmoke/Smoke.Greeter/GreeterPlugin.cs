using EByte.Splicer;
using EByte.Splicer.Smoke.Greeter.Contracts;
using Microsoft.Extensions.DependencyInjection;

[assembly: SplicerPlugin("d8dcc066-9ce4-48dc-924e-773effe0280f", "Smoke.Greeter")]

namespace EByte.Splicer.Smoke.Greeter;

/// <summary>Registers the greeter service.</summary>
public sealed class GreeterPlugin : IPlugin
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<IGreeter, GreeterService>();
    }
}
