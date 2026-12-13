using EByte.Splicer.Samples.Greeter.Contracts;

namespace EByte.Splicer.Samples.LoudGreeter;

/// <summary>Greets loudly.</summary>
internal sealed class LoudGreeterService : IGreeter
{
    /// <inheritdoc />
    public string Greet(string name)
    {
        return $"HEY, {name.ToUpperInvariant()}!";
    }
}
