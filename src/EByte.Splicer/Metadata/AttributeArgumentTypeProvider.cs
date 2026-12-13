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

    public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();

    public string GetSystemType() => "System.Type";

    public string GetSZArrayType(string elementType) => elementType + "[]";

    // Full names, so that IsSystemType recognizes System.Type parameters.
    public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
    {
        var type = reader.GetTypeDefinition(handle);
        return FullName(reader.GetString(type.Namespace), reader.GetString(type.Name));
    }

    public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
    {
        var type = reader.GetTypeReference(handle);
        return FullName(reader.GetString(type.Namespace), reader.GetString(type.Name));
    }

    public string GetTypeFromSerializedName(string name) => name;

    public PrimitiveTypeCode GetUnderlyingEnumType(string type) => PrimitiveTypeCode.Int32;

    public bool IsSystemType(string type) => type == "System.Type";

    private static string FullName(string ns, string name) => ns.Length == 0 ? name : ns + "." + name;
}
