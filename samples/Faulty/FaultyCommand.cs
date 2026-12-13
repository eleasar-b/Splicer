using EByte.Splicer.Samples.HostContracts;

namespace EByte.Splicer.Samples.Faulty;

/// <summary>A command the host can find, to check when the Faulty plug-in becomes visible.</summary>
internal sealed class FaultyCommand : ICommand
{
    /// <inheritdoc />
    public string Execute(string input)
    {
        return input;
    }
}
