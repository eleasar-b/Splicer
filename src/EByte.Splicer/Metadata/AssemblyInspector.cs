using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using EByte.Splicer.Loading;

namespace EByte.Splicer.Metadata;

/// <summary>
/// Reads what Splicer needs to know about an assembly straight from its metadata, without loading it.
/// </summary>
internal static class AssemblyInspector
{
    /// <summary>Reads the facts of one assembly file.</summary>
    /// <param name="path">Path of the file.</param>
    /// <returns>The facts, or null if the file is not a .NET assembly (e.g. a native DLL).</returns>
    /// <exception cref="PluginException">The file is damaged or incomplete.</exception>
    public static AssemblyFacts? TryRead(string path)
    {
        try
        {
            return Read(path);
        }
        catch (BadImageFormatException ex)
        {
            throw new PluginException($"'{path}' is not a valid DLL: {ex.Message}", ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new PluginException($"'{path}' cannot be read: {ex.Message}", ex);
        }
    }

    private static AssemblyFacts? Read(string path)
    {
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        if (!pe.HasMetadata)
        {
            return null;
        }

        var md = pe.GetMetadataReader();
        if (!md.IsAssembly)
        {
            return null;
        }

        var assembly = md.GetAssemblyDefinition();
        var isContract = false;
        PluginAttributeData? plugin = null;
        string? informationalVersion = null;
        var attributes = new List<AssemblyAttributeData>();

        foreach (var handle in assembly.GetCustomAttributes())
        {
            var attribute = md.GetCustomAttribute(handle);
            var typeName = GetAttributeTypeName(md, attribute);
            if (AssemblyAttributeReader.TryRead(FullName(typeName.Namespace, typeName.Name), attribute) is { } read)
            {
                attributes.Add(read);
            }

            switch (typeName)
            {
                case ("EByte.Splicer", "SplicerContractAttribute"):
                    isContract = true;
                    break;
                case ("EByte.Splicer", "SplicerPluginAttribute"):
                    plugin = ReadPluginAttribute(attribute.DecodeValue(AttributeArgumentTypeProvider.Instance));
                    break;
                case ("System.Reflection", "AssemblyInformationalVersionAttribute"):
                    informationalVersion = attribute.DecodeValue(AttributeArgumentTypeProvider.Instance).FixedArguments.FirstOrDefault().Value as string;
                    break;
            }
        }

        var references = md.AssemblyReferences
            .Select(h => md.GetAssemblyReference(h))
            .Select(r => new AssemblyIdentity(md.GetString(r.Name), r.Version))
            .ToList();

        var (hasEntry, pluginBases, externalBases) = ScanTypes(md);
        return new AssemblyFacts(new AssemblyIdentity(md.GetString(assembly.Name), assembly.Version), path, isContract, plugin, hasEntry, references)
        {
            InformationalVersion = informationalVersion,
            Attributes = attributes,
            PluginBaseTypes = pluginBases,
            ExternalBases = externalBases,
        };
    }

    /// <summary>
    /// Scans the non-nested classes (the same rule as <see cref="PluginActivator"/>). A class implements
    /// EByte.Splicer.IPlugin if it lists it or a base class in the same assembly does; generic base classes
    /// count too. Base classes from other assemblies cannot be followed without loading them, so they
    /// are returned for the caller to match against the other assemblies of the folder.
    /// </summary>
    /// <returns>
    /// Whether a public, non-abstract class implements IPlugin; the full names of all classes that do
    /// (base classes for other assemblies); and the external base classes of public, non-abstract classes.
    /// </returns>
    private static (bool HasEntry, IReadOnlySet<string> PluginBases, IReadOnlyList<(string Assembly, string Type)> ExternalBases) ScanTypes(MetadataReader md)
    {
        var hasEntry = false;
        var pluginBases = new HashSet<string>(StringComparer.Ordinal);
        var externalBases = new List<(string, string)>();
        foreach (var handle in md.TypeDefinitions)
        {
            var type = md.GetTypeDefinition(handle);
            if (type.IsNested || (type.Attributes & TypeAttributes.Interface) != 0)
            {
                continue;
            }

            var implements = ImplementsPlugin(md, handle, out var external);
            var isEntryCandidate = (type.Attributes & TypeAttributes.VisibilityMask) == TypeAttributes.Public
                && (type.Attributes & TypeAttributes.Abstract) == 0;
            if (implements)
            {
                pluginBases.Add(FullName(md.GetString(type.Namespace), md.GetString(type.Name)));
                hasEntry |= isEntryCandidate;
            }
            else if (isEntryCandidate && external is { } e)
            {
                externalBases.Add(e);
            }
        }

        return (hasEntry, pluginBases, externalBases);
    }

    private static bool ImplementsPlugin(MetadataReader md, TypeDefinitionHandle handle, out (string Assembly, string Type)? externalBase)
    {
        externalBase = null;
        for (var depth = 0; depth < 64; depth++)
        {
            var type = md.GetTypeDefinition(handle);
            foreach (var implHandle in type.GetInterfaceImplementations())
            {
                var iface = md.GetInterfaceImplementation(implHandle).Interface;
                if (iface.Kind == HandleKind.TypeReference
                    && md.GetTypeReference((TypeReferenceHandle)iface) is var reference
                    && md.GetString(reference.Namespace) == "EByte.Splicer"
                    && md.GetString(reference.Name) == "IPlugin")
                {
                    return true;
                }
            }

            var baseType = GenericDefinition(md, type.BaseType);
            if (baseType.IsNil)
            {
                return false; // <Module>, or a base this method cannot read
            }

            if (baseType.Kind == HandleKind.TypeReference)
            {
                var reference = md.GetTypeReference((TypeReferenceHandle)baseType);
                if (reference.ResolutionScope.Kind == HandleKind.AssemblyReference)
                {
                    var assembly = md.GetString(md.GetAssemblyReference((AssemblyReferenceHandle)reference.ResolutionScope).Name);
                    externalBase = (assembly, FullName(md.GetString(reference.Namespace), md.GetString(reference.Name)));
                }

                return false;
            }

            if (baseType.Kind != HandleKind.TypeDefinition)
            {
                return false;
            }

            handle = (TypeDefinitionHandle)baseType;
        }

        return false;
    }

    /// <returns>For a generic instantiation such as <c>PluginBase&lt;Options&gt;</c>, the generic type; otherwise the handle itself.</returns>
    private static EntityHandle GenericDefinition(MetadataReader md, EntityHandle handle)
    {
        if (handle.Kind != HandleKind.TypeSpecification)
        {
            return handle;
        }

        var blob = md.GetBlobReader(md.GetTypeSpecification((TypeSpecificationHandle)handle).Signature);
        return blob.ReadSignatureTypeCode() == SignatureTypeCode.GenericTypeInstance
               && blob.ReadSignatureTypeCode() == SignatureTypeCode.TypeHandle
            ? blob.ReadTypeHandle()
            : default;
    }

    private static PluginAttributeData ReadPluginAttribute(CustomAttributeValue<string> value)
    {
        string? Named(string name) => value.NamedArguments.FirstOrDefault(a => a.Name == name).Value as string;
        return new PluginAttributeData(
            value.FixedArguments.ElementAtOrDefault(0).Value as string,
            value.FixedArguments.ElementAtOrDefault(1).Value as string)
        {
            DisplayName = Named(nameof(PluginAttributeData.DisplayName)),
            Version = Named(nameof(PluginAttributeData.Version)),
        };
    }

    private static string FullName(string ns, string name) => ns.Length == 0 ? name : ns + "." + name;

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
}
