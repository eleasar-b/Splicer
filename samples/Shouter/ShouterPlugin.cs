using Greeter.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Samples.HostContracts;
using Splicer;

namespace Shouter;

/// <summary>
/// Gets the Greeter plug-in's IGreeter injected through its constructor, calls it directly
/// (no proxy, no RPC) and offers the host an ICommand.
/// </summary>
public sealed class ShouterPlugin : IPlugin
{
    public void ConfigureServices(IServiceCollection services)
        => services.AddSingleton<ICommand, ShoutCommand>();
}

internal sealed class ShoutCommand(IGreeter greeter) : ICommand
{
    public string Execute(string input) => greeter.Greet(input).ToUpperInvariant();
}
