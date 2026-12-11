using Greeter.Contracts;
using Samples.HostContracts;

namespace Shouter;

/// <summary>
/// Gets the Greeter plug-in's <see cref="IGreeter"/> injected and calls it directly (no proxy, no RPC).
/// </summary>
/// <param name="greeter">The Greeter plug-in's service.</param>
internal sealed class ShoutCommand(IGreeter greeter) : ICommand
{
    /// <inheritdoc />
    public string Execute(string input) => greeter.Greet(input).ToUpperInvariant();
}
