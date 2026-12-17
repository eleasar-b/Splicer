using System.Collections.Immutable;
using System.Reflection.Metadata;

namespace EByte.Splicer.Metadata;

/// <summary>
/// Decodes constructor signatures into <see cref="ParameterShape"/>s: reference types from other
/// assemblies and <see cref="IEnumerable{T}"/> of them. Everything else (value types, arrays, other
/// generic types, the assembly's own types) decodes to null.
/// </summary>
internal sealed class ParameterShapeProvider : ISignatureTypeProvider<ParameterShape?, object?>
{
    private const string EnumerableName = "System.Collections.Generic.IEnumerable`1";

    /// <summary>Gets the shared instance.</summary>
    public static ParameterShapeProvider Instance { get; } = new();

    private ParameterShapeProvider()
    {
    }

    public ParameterShape? GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
    {
        return rawTypeKind == (byte)SignatureTypeKind.ValueType || MetadataNames.Identity(reader, handle) is not { } typeIdentity
            ? null
            : new ParameterShape(typeIdentity, false);
    }

    public ParameterShape? GetGenericInstantiation(ParameterShape? genericType, ImmutableArray<ParameterShape?> typeArguments)
    {
        return genericType is { IsEnumerable: false, Type.FullName: EnumerableName } && typeArguments is [{ IsEnumerable: false } element]
            ? element with { IsEnumerable = true }
            : null;
    }

    public ParameterShape? GetModifiedType(ParameterShape? modifier, ParameterShape? unmodifiedType, bool isRequired)
    {
        return unmodifiedType;
    }

    public ParameterShape? GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
    {
        return null;
    }

    public ParameterShape? GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind)
    {
        return null;
    }

    public ParameterShape? GetPrimitiveType(PrimitiveTypeCode typeCode)
    {
        return null;
    }

    public ParameterShape? GetSZArrayType(ParameterShape? elementType)
    {
        return null;
    }

    public ParameterShape? GetArrayType(ParameterShape? elementType, ArrayShape shape)
    {
        return null;
    }

    public ParameterShape? GetByReferenceType(ParameterShape? elementType)
    {
        return null;
    }

    public ParameterShape? GetPointerType(ParameterShape? elementType)
    {
        return null;
    }

    public ParameterShape? GetPinnedType(ParameterShape? elementType)
    {
        return null;
    }

    public ParameterShape? GetFunctionPointerType(MethodSignature<ParameterShape?> signature)
    {
        return null;
    }

    public ParameterShape? GetGenericMethodParameter(object? genericContext, int index)
    {
        return null;
    }

    public ParameterShape? GetGenericTypeParameter(object? genericContext, int index)
    {
        return null;
    }
}
