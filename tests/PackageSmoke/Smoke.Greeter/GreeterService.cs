using Smoke.Greeter.Contracts;

namespace Smoke.Greeter;

/// <summary>Says hello.</summary>
internal sealed class GreeterService : IGreeter
{
    /// <inheritdoc />
    public string Greet(string name) => $"Hello, {name}!";
}
