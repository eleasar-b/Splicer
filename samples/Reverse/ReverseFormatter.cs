using EByte.Splicer.Samples.Formatting.Contracts;

namespace EByte.Splicer.Samples.Reverse;

/// <summary>Reverses text.</summary>
internal sealed class ReverseFormatter : IFormatter
{
    /// <inheritdoc />
    public string Format(string text)
    {
        return new(text.Reverse().ToArray());
    }
}
