using EByte.Splicer;
using EByte.Splicer.Samples.Greeter.Contracts;
using EByte.Splicer.Samples.HostContracts;
using Microsoft.Extensions.DependencyInjection;

[assembly: SplicerPlugin("d0c8af6d-0bd4-4a18-bc8b-932807ce01a3", "LoudGreeter")]

namespace EByte.Splicer.Samples.LoudGreeter;

/// <summary>
/// Depends on Greeter and adds a second <see cref="IGreeter"/>. Its command greets with every greeter
/// there is, so each one must appear exactly once.
/// </summary>
public sealed class LoudGreeterPlugin : IPlugin
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
    {
        services
            .AddSingleton<IGreeter, LoudGreeterService>()
            .AddSingleton<ICommand, GreetAllCommand>();
    }
}
