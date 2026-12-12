using Greeter.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Samples.HostContracts;
using Splicer;

[assembly: SplicerPlugin("d0c8af6d-0bd4-4a18-bc8b-932807ce01a3", "LoudGreeter")]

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
