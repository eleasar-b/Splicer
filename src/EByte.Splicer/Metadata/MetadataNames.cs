using System.Reflection.Metadata;

namespace EByte.Splicer.Metadata;

/// <summary>Turns metadata handles into type names.</summary>
internal static class MetadataNames
{
    /// <summary>Joins a namespace and a type name.</summary>
    /// <param name="ns">The namespace, possibly empty.</param>
    /// <param name="name">The type name.</param>
    /// <returns>The full name.</returns>
    public static string FullName(string ns, string name)
    {
        return ns.Length == 0 ? name : ns + "." + name;
    }

    /// <summary>Names a type that another assembly defines.</summary>
    /// <param name="metadataReader">The referencing assembly's metadata.</param>
    /// <param name="typeReferenceHandle">The reference.</param>
    /// <returns>The type, or null if it is not defined in another assembly (such as a module-local reference).</returns>
    public static TypeIdentity? Identity(MetadataReader metadataReader, TypeReferenceHandle typeReferenceHandle)
    {
        var typeReference = metadataReader.GetTypeReference(typeReferenceHandle);
        var name = FullName(metadataReader.GetString(typeReference.Namespace), metadataReader.GetString(typeReference.Name));
        switch (typeReference.ResolutionScope.Kind)
        {
            case HandleKind.AssemblyReference:
                var assemblyReference = metadataReader.GetAssemblyReference((AssemblyReferenceHandle)typeReference.ResolutionScope);
                return new TypeIdentity(metadataReader.GetString(assemblyReference.Name), name);
            case HandleKind.TypeReference:
                return Identity(metadataReader, (TypeReferenceHandle)typeReference.ResolutionScope) is { } outer
                    ? outer with { FullName = outer.FullName + "+" + name }
                    : null;
            default:
                return null;
        }
    }

    /// <summary>Names a type defined in the assembly itself.</summary>
    /// <param name="metadataReader">The assembly's metadata.</param>
    /// <param name="typeDefinitionHandle">The type.</param>
    /// <returns>The full name, with <c>+</c> before nested type names.</returns>
    public static string FullName(MetadataReader metadataReader, TypeDefinitionHandle typeDefinitionHandle)
    {
        var typeDefinition = metadataReader.GetTypeDefinition(typeDefinitionHandle);
        var name = FullName(metadataReader.GetString(typeDefinition.Namespace), metadataReader.GetString(typeDefinition.Name));
        return typeDefinition.IsNested ? FullName(metadataReader, typeDefinition.GetDeclaringType()) + "+" + name : name;
    }

    /// <summary>Reads the namespace and name of an attribute's type.</summary>
    /// <param name="metadataReader">The metadata.</param>
    /// <param name="customAttribute">The attribute.</param>
    /// <returns>The namespace and name, or empty strings if they cannot be read.</returns>
    public static (string Namespace, string Name) AttributeTypeName(MetadataReader metadataReader, CustomAttribute customAttribute)
    {
        EntityHandle typeEntityHandle;
        switch (customAttribute.Constructor.Kind)
        {
            case HandleKind.MemberReference:
                typeEntityHandle = metadataReader.GetMemberReference((MemberReferenceHandle)customAttribute.Constructor).Parent;
                break;
            case HandleKind.MethodDefinition:
                typeEntityHandle = metadataReader.GetMethodDefinition((MethodDefinitionHandle)customAttribute.Constructor).GetDeclaringType();
                break;
            default:
                return ("", "");
        }

        return typeEntityHandle.Kind switch
        {
            HandleKind.TypeReference => metadataReader.GetTypeReference((TypeReferenceHandle)typeEntityHandle) is var typeReference
                ? (metadataReader.GetString(typeReference.Namespace), metadataReader.GetString(typeReference.Name)) : default,
            HandleKind.TypeDefinition => metadataReader.GetTypeDefinition((TypeDefinitionHandle)typeEntityHandle) is var typeDefinition
                ? (metadataReader.GetString(typeDefinition.Namespace), metadataReader.GetString(typeDefinition.Name)) : default,
            _ => ("", ""),
        };
    }
}
