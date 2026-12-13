namespace EByte.Splicer;

/// <summary>The simple name and version of an assembly.</summary>
/// <param name="Name">The assembly's simple name.</param>
/// <param name="Version">The assembly version.</param>
public sealed record AssemblyIdentity(string Name, Version Version)
{
    /// <inheritdoc />
    public override string ToString()
    {
        return $"{Name} {Version}";
    }
}
