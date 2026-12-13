using EByte.Splicer.Smoke.Greeter.Contracts;

namespace EByte.Splicer.Smoke.Greeter;

/// <summary>Says hello.</summary>
internal sealed class GreeterService : IGreeter
{
    /// <inheritdoc />
    public string Greet(string name)
    {
        return $"Hello, {name}!";
    }
}
