using Smoke.Greeter.Contracts;
using Smoke.HostContracts;

namespace Smoke.Shouter;

/// <summary>Greets loudly, using the Greeter plug-in.</summary>
/// <param name="greeter">The greeter from the Greeter plug-in.</param>
internal sealed class ShoutCommand(IGreeter greeter) : ICommand
{
    /// <inheritdoc />
    public string Execute(string input) => greeter.Greet(input).ToUpperInvariant();
}
