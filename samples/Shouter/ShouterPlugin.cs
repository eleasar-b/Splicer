using Greeter.Contracts;
using Samples.HostContracts;
using Splicer;

namespace Shouter;

/// <summary>Uses the Greeter plug-in's IGreeter directly, without RPC, and offers the host an ICommand.</summary>
public sealed class ShouterPlugin : IPlugin
{
    public void Start(IPluginContext context)
        => context.Provide<ICommand>(new ShoutCommand(context.Require<IGreeter>()));

    public void Stop() { }

    private sealed class ShoutCommand(IGreeter greeter) : ICommand
    {
        public string Execute(string input) => greeter.Greet(input).ToUpperInvariant();
    }
}
