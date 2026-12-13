using System.Reflection.Metadata;

namespace EByte.Splicer.Metadata;

/// <summary>Just enough of a type provider to decode custom attribute arguments of simple types.</summary>
internal sealed class AttributeArgumentTypeProvider : ICustomAttributeTypeProvider<string>
{
    /// <summary>Gets the shared instance.</summary>
    public static AttributeArgumentTypeProvider Instance { get; } = new();

    private AttributeArgumentTypeProvider()
    {
    }

    public string GetPrimitiveType(PrimitiveTypeCode primitiveTypeCode)
    {
        return primitiveTypeCode.ToString();
    }

    public string GetSystemType()
    {
        return "System.Type";
    }

    public string GetSZArrayType(string elementType)
    {
        return elementType + "[]";
    }

    // Full names, so that IsSystemType recognizes System.Type parameters.
    public string GetTypeFromDefinition(MetadataReader metadataReader, TypeDefinitionHandle typeDefinitionHandle, byte rawTypeKind)
    {
        var typeDefinition = metadataReader.GetTypeDefinition(typeDefinitionHandle);
        return FullName(metadataReader.GetString(typeDefinition.Namespace), metadataReader.GetString(typeDefinition.Name));
    }

    public string GetTypeFromReference(MetadataReader metadataReader, TypeReferenceHandle typeReferenceHandle, byte rawTypeKind)
    {
        var typeReference = metadataReader.GetTypeReference(typeReferenceHandle);
        return FullName(metadataReader.GetString(typeReference.Namespace), metadataReader.GetString(typeReference.Name));
    }

    public string GetTypeFromSerializedName(string name)
    {
        return name;
    }

    public PrimitiveTypeCode GetUnderlyingEnumType(string type)
    {
        return PrimitiveTypeCode.Int32;
    }

    public bool IsSystemType(string type)
    {
        return type == "System.Type";
    }

    private static string FullName(string ns, string name)
    {
        return ns.Length == 0 ? name : ns + "." + name;
    }
}
