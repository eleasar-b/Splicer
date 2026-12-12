using Greeter.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Samples.HostContracts;
using Splicer;

namespace LoudGreeter;

/// <summary>
/// Depends on Greeter and adds a second <see cref="IGreeter"/>. Its command greets with every greeter
/// there is, so each one must appear exactly once.
/// </summary>
public sealed class LoudGreeterPlugin : IPlugin
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
        => services
            .AddSingleton<IGreeter, LoudGreeterService>()
            .AddSingleton<ICommand, GreetAllCommand>();
}
