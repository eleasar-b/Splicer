using Greeter.Contracts;

namespace LoudGreeter;

/// <summary>Greets loudly.</summary>
internal sealed class LoudGreeterService : IGreeter
{
    /// <inheritdoc />
    public string Greet(string name) => $"HEY, {name.ToUpperInvariant()}!";
}
