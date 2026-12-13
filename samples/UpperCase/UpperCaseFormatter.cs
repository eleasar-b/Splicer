using EByte.Splicer.Samples.Formatting.Contracts;

namespace EByte.Splicer.Samples.UpperCase;

/// <summary>Upper-cases text.</summary>
internal sealed class UpperCaseFormatter : IFormatter
{
    /// <inheritdoc />
    public string Format(string text)
    {
        return text.ToUpperInvariant();
    }
}
