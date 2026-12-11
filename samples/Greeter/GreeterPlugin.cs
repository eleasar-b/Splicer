using Greeter.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Splicer;

namespace Greeter;

/// <summary>Provides <see cref="IGreeter"/> to other plug-ins.</summary>
public sealed class GreeterPlugin : IPlugin
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
        => services.AddSingleton<IGreeter, GreeterService>();
}
