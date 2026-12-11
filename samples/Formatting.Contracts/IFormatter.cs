[assembly: Splicer.SplicerContract]

namespace Formatting.Contracts;

/// <summary>An extension point that several plug-ins implement.</summary>
public interface IFormatter
{
    /// <summary>Formats a text.</summary>
    /// <param name="text">The input text.</param>
    /// <returns>The formatted text.</returns>
    string Format(string text);
}
