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
        using var fileStream = File.OpenRead(path);
        using var peReader = new PEReader(fileStream);
        if (!peReader.HasMetadata)
        {
            return null;
        }

        var metadataReader = peReader.GetMetadataReader();
        if (!metadataReader.IsAssembly)
        {
            return null;
        }

        var assemblyDefinition = metadataReader.GetAssemblyDefinition();
        var isContract = false;
        PluginAttributeData? pluginAttributeData = null;
        string? informationalVersion = null;
        var attributes = new List<AssemblyAttributeData>();

        foreach (var customAttributeHandle in assemblyDefinition.GetCustomAttributes())
        {
            var customAttribute = metadataReader.GetCustomAttribute(customAttributeHandle);
            var typeName = GetAttributeTypeName(metadataReader, customAttribute);
            if (AssemblyAttributeReader.TryRead(FullName(typeName.Namespace, typeName.Name), customAttribute) is { } readAssemblyAttributeData)
            {
                attributes.Add(readAssemblyAttributeData);
            }

            switch (typeName)
            {
                case ("EByte.Splicer", "SplicerContractAttribute"):
                    isContract = true;
                    break;
                case ("EByte.Splicer", "SplicerPluginAttribute"):
                    pluginAttributeData = ReadPluginAttribute(customAttribute.DecodeValue(AttributeArgumentTypeProvider.Instance));
                    break;
                case ("System.Reflection", "AssemblyInformationalVersionAttribute"):
                    informationalVersion = customAttribute.DecodeValue(AttributeArgumentTypeProvider.Instance).FixedArguments.FirstOrDefault().Value as string;
                    break;
            }
        }

        var references = metadataReader.AssemblyReferences
            .Select(h => metadataReader.GetAssemblyReference(h))
            .Select(r => new AssemblyIdentity(metadataReader.GetString(r.Name), r.Version))
            .ToList();

        var (hasEntry, pluginBases, externalBases) = ScanTypes(metadataReader);
        return new AssemblyFacts(new AssemblyIdentity(metadataReader.GetString(assemblyDefinition.Name), assemblyDefinition.Version), path, isContract, pluginAttributeData, hasEntry, references)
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
    private static (bool HasEntry, IReadOnlySet<string> PluginBases, IReadOnlyList<(string Assembly, string Type)> ExternalBases) ScanTypes(MetadataReader metadataReader)
    {
        var hasEntry = false;
        var pluginBases = new HashSet<string>(StringComparer.Ordinal);
        var externalBases = new List<(string, string)>();
        foreach (var typeDefinitionHandle in metadataReader.TypeDefinitions)
        {
            var typeDefinition = metadataReader.GetTypeDefinition(typeDefinitionHandle);
            if (typeDefinition.IsNested || (typeDefinition.Attributes & TypeAttributes.Interface) != 0)
            {
                continue;
            }

            var implements = ImplementsPlugin(metadataReader, typeDefinitionHandle, out var external);
            var isEntryCandidate = (typeDefinition.Attributes & TypeAttributes.VisibilityMask) == TypeAttributes.Public
                && (typeDefinition.Attributes & TypeAttributes.Abstract) == 0;
            if (implements)
            {
                pluginBases.Add(FullName(metadataReader.GetString(typeDefinition.Namespace), metadataReader.GetString(typeDefinition.Name)));
                hasEntry |= isEntryCandidate;
            }
            else if (isEntryCandidate && external is { } e)
            {
                externalBases.Add(e);
            }
        }

        return (hasEntry, pluginBases, externalBases);
    }

    private static bool ImplementsPlugin(MetadataReader metadataReader, TypeDefinitionHandle typeDefinitionHandle, out (string Assembly, string Type)? externalBase)
    {
        externalBase = null;
        for (var depth = 0; depth < 64; depth++)
        {
            var typeDefinition = metadataReader.GetTypeDefinition(typeDefinitionHandle);
            foreach (var interfaceImplementationHandle in typeDefinition.GetInterfaceImplementations())
            {
                var ifaceEntityHandle = metadataReader.GetInterfaceImplementation(interfaceImplementationHandle).Interface;
                if (ifaceEntityHandle.Kind == HandleKind.TypeReference
                    && metadataReader.GetTypeReference((TypeReferenceHandle)ifaceEntityHandle) is var typeReference
                    && metadataReader.GetString(typeReference.Namespace) == "EByte.Splicer"
                    && metadataReader.GetString(typeReference.Name) == "IPlugin")
                {
                    return true;
                }
            }

            var baseTypeEntityHandle = GenericDefinition(metadataReader, typeDefinition.BaseType);
            if (baseTypeEntityHandle.IsNil)
            {
                return false; // <Module>, or a base this method cannot read
            }

            if (baseTypeEntityHandle.Kind == HandleKind.TypeReference)
            {
                var reference = metadataReader.GetTypeReference((TypeReferenceHandle)baseTypeEntityHandle);
                if (reference.ResolutionScope.Kind == HandleKind.AssemblyReference)
                {
                    var assembly = metadataReader.GetString(metadataReader.GetAssemblyReference((AssemblyReferenceHandle)reference.ResolutionScope).Name);
                    externalBase = (assembly, FullName(metadataReader.GetString(reference.Namespace), metadataReader.GetString(reference.Name)));
                }

                return false;
            }

            if (baseTypeEntityHandle.Kind != HandleKind.TypeDefinition)
            {
                return false;
            }

            typeDefinitionHandle = (TypeDefinitionHandle)baseTypeEntityHandle;
        }

        return false;
    }

    /// <returns>For a generic instantiation such as <c>PluginBase&lt;Options&gt;</c>, the generic type; otherwise the handle itself.</returns>
    private static EntityHandle GenericDefinition(MetadataReader metadataReader, EntityHandle entityHandle)
    {
        if (entityHandle.Kind != HandleKind.TypeSpecification)
        {
            return entityHandle;
        }

        var blobReader = metadataReader.GetBlobReader(metadataReader.GetTypeSpecification((TypeSpecificationHandle)entityHandle).Signature);
        return blobReader.ReadSignatureTypeCode() == SignatureTypeCode.GenericTypeInstance
               && blobReader.ReadSignatureTypeCode() == SignatureTypeCode.TypeHandle
            ? blobReader.ReadTypeHandle()
            : default;
    }

    private static PluginAttributeData ReadPluginAttribute(CustomAttributeValue<string> value)
    {
        string? Named(string name)
        {
            return value.NamedArguments.FirstOrDefault(a => a.Name == name).Value as string;
        }

        return new PluginAttributeData(
            value.FixedArguments.ElementAtOrDefault(0).Value as string,
            value.FixedArguments.ElementAtOrDefault(1).Value as string)
        {
            DisplayName = Named(nameof(PluginAttributeData.DisplayName)),
            Version = Named(nameof(PluginAttributeData.Version)),
            Description = Named(nameof(PluginAttributeData.Description)),
            Authors = Named(nameof(PluginAttributeData.Authors)),
        };
    }

    private static string FullName(string ns, string name)
    {
        return ns.Length == 0 ? name : ns + "." + name;
    }

    private static (string Namespace, string Name) GetAttributeTypeName(MetadataReader metadataReader, CustomAttribute customAttribute)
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
