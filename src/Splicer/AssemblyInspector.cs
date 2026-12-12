using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Splicer;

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
                    var value = attribute.DecodeValue(AttributeArgumentTypeProvider.Instance);
                    pluginId = value.FixedArguments.FirstOrDefault().Value as string;
                    break;
            }
        }

        var references = md.AssemblyReferences
            .Select(h => md.GetAssemblyReference(h))
            .Select(r => new AssemblyIdentity(md.GetString(r.Name), r.Version))
            .ToList();

        return new AssemblyFacts(new AssemblyIdentity(md.GetString(assembly.Name), assembly.Version), path, isContract, pluginId, HasPluginEntry(md), references);
    }

    /// <summary>
    /// True if the assembly has a public, non-abstract, non-nested class that implements Splicer.IPlugin,
    /// directly or through base classes in the same assembly (the same rule as <see cref="PluginActivator"/>).
    /// Base classes from other assemblies cannot be followed without loading them.
    /// </summary>
    private static bool HasPluginEntry(MetadataReader md)
    {
        foreach (var handle in md.TypeDefinitions)
        {
            var type = md.GetTypeDefinition(handle);
            var attributes = type.Attributes;
            if ((attributes & TypeAttributes.VisibilityMask) != TypeAttributes.Public
                || (attributes & (TypeAttributes.Abstract | TypeAttributes.Interface)) != 0)
            {
                continue;
            }

            if (ImplementsPlugin(md, handle))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ImplementsPlugin(MetadataReader md, TypeDefinitionHandle handle)
    {
        for (var depth = 0; depth < 64; depth++)
        {
            var type = md.GetTypeDefinition(handle);
            foreach (var implHandle in type.GetInterfaceImplementations())
            {
                var iface = md.GetInterfaceImplementation(implHandle).Interface;
                if (iface.Kind == HandleKind.TypeReference
                    && md.GetTypeReference((TypeReferenceHandle)iface) is var reference
                    && md.GetString(reference.Namespace) == "Splicer"
                    && md.GetString(reference.Name) == "IPlugin")
                {
                    return true;
                }
            }

            if (type.BaseType.Kind != HandleKind.TypeDefinition)
            {
                return false; // System.Object, or a base class from another assembly
            }

            handle = (TypeDefinitionHandle)type.BaseType;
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
}
