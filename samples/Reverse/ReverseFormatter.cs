using Formatting.Contracts;

namespace Reverse;

/// <summary>Reverses text.</summary>
internal sealed class ReverseFormatter : IFormatter
{
    /// <inheritdoc />
    public string Format(string text) => new(text.Reverse().ToArray());
}
