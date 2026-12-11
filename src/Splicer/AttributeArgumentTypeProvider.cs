using System.Reflection.Metadata;

namespace Splicer;

/// <summary>Just enough of a type provider to decode custom attribute arguments of simple types.</summary>
internal sealed class AttributeArgumentTypeProvider : ICustomAttributeTypeProvider<string>
{
    /// <summary>Gets the shared instance.</summary>
    public static AttributeArgumentTypeProvider Instance { get; } = new();

    private AttributeArgumentTypeProvider()
    {
    }

    public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();

    public string GetSystemType() => "System.Type";

    public string GetSZArrayType(string elementType) => elementType + "[]";

    public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
        => reader.GetString(reader.GetTypeDefinition(handle).Name);

    public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
        => reader.GetString(reader.GetTypeReference(handle).Name);

    public string GetTypeFromSerializedName(string name) => name;

    public PrimitiveTypeCode GetUnderlyingEnumType(string type) => PrimitiveTypeCode.Int32;

    public bool IsSystemType(string type) => type == "System.Type";
}
