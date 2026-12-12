using Greeter.Contracts;
using Samples.HostContracts;
using Splicer;

namespace LoudGreeter;

/// <summary>Greets with every <see cref="IGreeter"/> of every loaded plug-in.</summary>
/// <param name="greeters">All greeters.</param>
internal sealed class GreetAllCommand(IExtensions<IGreeter> greeters) : ICommand
{
    /// <inheritdoc />
    public string Execute(string input) => string.Join(" | ", greeters.GetAll().Select(g => g.Greet(input)));
}
