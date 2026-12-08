using Greeter.Contracts;
using Samples.HostContracts;
using Splicer;

namespace Shouter;

/// <summary>Nutzt den IGreeter des Greeter-Plug-ins direkt, ohne RPC, und bietet dem Host ein ICommand an.</summary>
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
