using System.Text.RegularExpressions;

namespace EByte.Splicer.Tests.Support;

/// <summary>
/// Dependency injection may pick either public constructor, so the stream is optional; the private one
/// is never picked, so its version is no dependency at all.
/// </summary>
internal sealed class ScannedOverloads
{
    /// <summary>Initializes a new instance of the <see cref="ScannedOverloads"/> class without a stream.</summary>
    public ScannedOverloads()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ScannedOverloads"/> class.</summary>
    /// <param name="memoryStream">A stream.</param>
    public ScannedOverloads(MemoryStream memoryStream)
    {
        MemoryStream = memoryStream;
    }

    private ScannedOverloads(Version version)
    {
        Version = version;
    }

    /// <summary>Gets the stream.</summary>
    public MemoryStream? MemoryStream { get; }

    /// <summary>Gets the version.</summary>
    public Version? Version { get; }

    /// <summary>Nested on purpose: the scan reads nested types and their nullable context too.</summary>
    internal sealed class Nested(Regex? regex)
    {
        /// <summary>Gets the expression.</summary>
        public Regex? Regex => regex;
    }
}
