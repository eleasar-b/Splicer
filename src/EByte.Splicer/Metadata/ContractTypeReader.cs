using System.Reflection;
using System.Reflection.Metadata;

namespace EByte.Splicer.Metadata;

/// <summary>Reads the public interfaces of a contract assembly and their attributes.</summary>
internal static class ContractTypeReader
{
    /// <summary>Reads the interfaces that other assemblies can see.</summary>
    /// <param name="metadataReader">The contract assembly's metadata.</param>
    /// <param name="assemblyName">The contract assembly's simple name.</param>
    /// <returns>The public interfaces, nested ones in public types included.</returns>
    public static IReadOnlyList<ContractTypeData> Read(MetadataReader metadataReader, string assemblyName)
    {
        var contractTypes = new List<ContractTypeData>();
        foreach (var typeDefinitionHandle in metadataReader.TypeDefinitions)
        {
            var typeDefinition = metadataReader.GetTypeDefinition(typeDefinitionHandle);
            if ((typeDefinition.Attributes & TypeAttributes.Interface) == 0 || !IsVisible(metadataReader, typeDefinition))
            {
                continue;
            }

            var attributes = new List<AssemblyAttributeData>();
            foreach (var customAttributeHandle in typeDefinition.GetCustomAttributes())
            {
                var customAttribute = metadataReader.GetCustomAttribute(customAttributeHandle);
                var (ns, name) = MetadataNames.AttributeTypeName(metadataReader, customAttribute);
                if (AssemblyAttributeReader.TryRead(MetadataNames.FullName(ns, name), customAttribute) is { } assemblyAttributeData)
                {
                    attributes.Add(assemblyAttributeData);
                }
            }

            contractTypes.Add(new ContractTypeData(new TypeIdentity(assemblyName, MetadataNames.FullName(metadataReader, typeDefinitionHandle)), attributes));
        }

        return contractTypes;
    }

    private static bool IsVisible(MetadataReader metadataReader, TypeDefinition typeDefinition)
    {
        while (true)
        {
            var visibility = typeDefinition.Attributes & TypeAttributes.VisibilityMask;
            if (!typeDefinition.IsNested)
            {
                return visibility == TypeAttributes.Public;
            }

            if (visibility != TypeAttributes.NestedPublic)
            {
                return false;
            }

            typeDefinition = metadataReader.GetTypeDefinition(typeDefinition.GetDeclaringType());
        }
    }
}
