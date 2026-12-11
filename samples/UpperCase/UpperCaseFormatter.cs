using Formatting.Contracts;

namespace UpperCase;

/// <summary>Upper-cases text.</summary>
internal sealed class UpperCaseFormatter : IFormatter
{
    /// <inheritdoc />
    public string Format(string text) => text.ToUpperInvariant();
}
