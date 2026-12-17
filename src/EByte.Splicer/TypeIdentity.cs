namespace EByte.Splicer;

/// <summary>A type named by its assembly and full name, read from metadata without loading it.</summary>
/// <param name="AssemblyName">The simple name of the assembly that defines the type.</param>
/// <param name="FullName">
/// The type's full name as in <see cref="Type.FullName"/>, such as <c>Acme.Contracts.IDocumentServer</c>;
/// nested types are separated with <c>+</c>, generic types end in a backtick and their arity.
/// </param>
public sealed record TypeIdentity(string AssemblyName, string FullName)
{
    /// <summary>Gets a value indicating whether this is the given type, compared by assembly name and full name.</summary>
    /// <param name="type">The type to compare with.</param>
    /// <returns>True if both names match.</returns>
    public bool Is(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return string.Equals(type.FullName, FullName, StringComparison.Ordinal)
               && string.Equals(type.Assembly.GetName().Name, AssemblyName, StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return $"{FullName}, {AssemblyName}";
    }
}
