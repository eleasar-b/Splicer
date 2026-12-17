using EByte.Splicer.Samples.HostContracts;

namespace EByte.Splicer.Tests.Support;

/// <summary>A base class that implements a contract, for the service type scan.</summary>
internal abstract class ScannedPipelineBase : IPipeline
{
    /// <inheritdoc />
    public IReadOnlyList<string> Changes => [];

    /// <inheritdoc />
    public string Run(string input)
    {
        return input;
    }

    /// <inheritdoc />
    public void KeepFormatters()
    {
    }

    /// <inheritdoc />
    public void ForgetFormatters()
    {
    }
}
