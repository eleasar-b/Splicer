using EByte.Splicer;
using EByte.Splicer.Samples.Greeter.Contracts;
using Microsoft.Extensions.DependencyInjection;

[assembly: SplicerPlugin("0d0d51db-cb14-4d06-a7ff-4341db1bb26f", "Greeter")]

namespace EByte.Splicer.Samples.Greeter;

/// <summary>Provides <see cref="IGreeter"/> to other plug-ins.</summary>
public sealed class GreeterPlugin : IPlugin
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<IGreeter, GreeterService>();
    }
}
