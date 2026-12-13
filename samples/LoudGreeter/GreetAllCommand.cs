using EByte.Splicer;
using EByte.Splicer.Samples.Greeter.Contracts;
using EByte.Splicer.Samples.HostContracts;

namespace EByte.Splicer.Samples.LoudGreeter;

/// <summary>Greets with every <see cref="IGreeter"/> of every loaded plug-in.</summary>
/// <param name="greeters">All greeters.</param>
internal sealed class GreetAllCommand(IExtensions<IGreeter> greeters) : ICommand
{
    /// <inheritdoc />
    public string Execute(string input)
    {
        return string.Join(" | ", greeters.GetAll().Select(g => g.Greet(input)));
    }
}
