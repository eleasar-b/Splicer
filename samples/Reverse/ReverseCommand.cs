using EByte.Splicer.Samples.Formatting.Contracts;
using EByte.Splicer.Samples.HostContracts;

namespace EByte.Splicer.Samples.Reverse;

/// <summary>Makes the formatter available to the host.</summary>
/// <param name="formatter">The plug-in's formatter.</param>
internal sealed class ReverseCommand(IFormatter formatter) : ICommand
{
    /// <inheritdoc />
    public string Execute(string input)
    {
        return formatter.Format(input);
    }
}
