using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Splicer;

/// <summary>
/// Reads what Splicer needs to know about an assembly straight from its metadata, without loading it.
/// </summary>
internal static class AssemblyInspector
{
    internal sealed record AssemblyFacts(
        string Name,
        string Path,
        bool IsContract,
        string? PluginId,
        bool HasPluginEntry,
        IReadOnlyList<string> References);

    /// <summary>Returns null if the file is not a .NET assembly (e.g. a native DLL).</summary>
    public static AssemblyFacts? TryRead(string path)
    {
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        if (!pe.HasMetadata) return null;

        var md = pe.GetMetadataReader();
        if (!md.IsAssembly) return null;

        var assembly = md.GetAssemblyDefinition();
        var isContract = false;
        string? pluginId = null;

        foreach (var handle in assembly.GetCustomAttributes())
        {
            var attribute = md.GetCustomAttribute(handle);
            switch (GetAttributeTypeName(md, attribute))
            {
                case ("Splicer", "SplicerContractAttribute"):
                    isContract = true;
                    break;
                case ("Splicer", "SplicerPluginAttribute"):
                    var value = attribute.DecodeValue(StringTypeProvider.Instance);
                    pluginId = value.FixedArguments.FirstOrDefault().Value as string;
                    break;
            }
        }

        var references = md.AssemblyReferences
            .Select(h => md.GetString(md.GetAssemblyReference(h).Name))
            .ToList();

        return new AssemblyFacts(md.GetString(assembly.Name), path, isContract, pluginId, HasPluginEntry(md), references);
    }

    /// <summary>True if the assembly has a public, non-abstract class that implements Splicer.IPlugin.</summary>
    private static bool HasPluginEntry(MetadataReader md)
    {
        foreach (var handle in md.TypeDefinitions)
        {
            var type = md.GetTypeDefinition(handle);
            var attributes = type.Attributes;
            if ((attributes & TypeAttributes.VisibilityMask) != TypeAttributes.Public) continue;
            if ((attributes & (TypeAttributes.Abstract | TypeAttributes.Interface)) != 0) continue;

            foreach (var implHandle in type.GetInterfaceImplementations())
            {
                var iface = md.GetInterfaceImplementation(implHandle).Interface;
                if (iface.Kind == HandleKind.TypeReference)
                {
                    var reference = md.GetTypeReference((TypeReferenceHandle)iface);
                    if (md.GetString(reference.Namespace) == "Splicer" && md.GetString(reference.Name) == "IPlugin")
                        return true;
                }
            }
        }
        return false;
    }

    private static (string Namespace, string Name) GetAttributeTypeName(MetadataReader md, CustomAttribute attribute)
    {
        EntityHandle typeHandle;
        switch (attribute.Constructor.Kind)
        {
            case HandleKind.MemberReference:
                typeHandle = md.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent;
                break;
            case HandleKind.MethodDefinition:
                typeHandle = md.GetMethodDefinition((MethodDefinitionHandle)attribute.Constructor).GetDeclaringType();
                break;
            default:
                return ("", "");
        }

        return typeHandle.Kind switch
        {
            HandleKind.TypeReference => md.GetTypeReference((TypeReferenceHandle)typeHandle) is var r
                ? (md.GetString(r.Namespace), md.GetString(r.Name)) : default,
            HandleKind.TypeDefinition => md.GetTypeDefinition((TypeDefinitionHandle)typeHandle) is var d
                ? (md.GetString(d.Namespace), md.GetString(d.Name)) : default,
            _ => ("", ""),
        };
    }

    /// <summary>Just enough of a type provider to decode attribute arguments of simple types.</summary>
    private sealed class StringTypeProvider : ICustomAttributeTypeProvider<string>
    {
        public static readonly StringTypeProvider Instance = new();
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
}
