using EByte.Splicer.Smoke.Greeter.Contracts;
using EByte.Splicer.Smoke.HostContracts;

namespace EByte.Splicer.Smoke.Shouter;

/// <summary>Greets loudly, using the Greeter plug-in.</summary>
/// <param name="greeter">The greeter from the Greeter plug-in.</param>
internal sealed class ShoutCommand(IGreeter greeter) : ICommand
{
    /// <inheritdoc />
    public string Execute(string input)
    {
        return greeter.Greet(input).ToUpperInvariant();
    }
}
