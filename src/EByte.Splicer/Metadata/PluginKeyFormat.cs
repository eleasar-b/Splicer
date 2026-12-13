using System.Text.RegularExpressions;

namespace EByte.Splicer.Metadata;

/// <summary>The format of plug-in keys, see <see cref="SplicerPluginAttribute"/>.</summary>
internal static partial class PluginKeyFormat
{
    /// <summary>Gets the maximum length of a key.</summary>
    public const int MaxLength = 64;

    /// <summary>Gets the comparer for keys: they are compared case-insensitively.</summary>
    public static StringComparer Comparer => StringComparer.OrdinalIgnoreCase;

    /// <summary>Checks whether a key has the required format.</summary>
    /// <param name="key">The key.</param>
    /// <returns>True if the key is valid.</returns>
    public static bool IsValid(string? key)
    {
        return key is { Length: > 0 and <= MaxLength } && Pattern().IsMatch(key);
    }

    // \z, not $: $ also matches before a trailing line break
    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9]*(\.[A-Za-z][A-Za-z0-9]*)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
