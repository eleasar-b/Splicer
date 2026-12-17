using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace EByte.Splicer.Metadata;

/// <summary>
/// Reads which interfaces from other assemblies a plug-in's classes implement and which services their
/// constructors take, from the main assembly's metadata, without loading it.
/// </summary>
internal static class ServiceTypeScanner
{
    private const string CompilerServices = "System.Runtime.CompilerServices";

    // A nullable reference type in the compiler's NullableAttribute encoding.
    private const byte Annotated = 2;

    /// <summary>Scans the non-abstract classes of an assembly.</summary>
    /// <param name="path">Path of the assembly.</param>
    /// <returns>The implemented interfaces and the constructor dependencies.</returns>
    /// <exception cref="PluginException">The file cannot be read.</exception>
    public static (IReadOnlyList<TypeIdentity> Interfaces, IReadOnlyList<ServiceDependency> Dependencies) Read(string path)
    {
        try
        {
            using var fileStream = File.OpenRead(path);
            using var peReader = new PEReader(fileStream);
            return Scan(peReader.GetMetadataReader());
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

    private static (IReadOnlyList<TypeIdentity>, IReadOnlyList<ServiceDependency>) Scan(MetadataReader metadataReader)
    {
        var interfaces = new List<TypeIdentity>();
        var dependencies = new Dictionary<TypeIdentity, ServiceDependencyKind>();
        foreach (var typeDefinitionHandle in metadataReader.TypeDefinitions)
        {
            var typeDefinition = metadataReader.GetTypeDefinition(typeDefinitionHandle);
            if ((typeDefinition.Attributes & (TypeAttributes.Interface | TypeAttributes.Abstract)) != 0)
            {
                continue;
            }

            foreach (var typeIdentity in ImplementedInterfaces(metadataReader, typeDefinitionHandle))
            {
                if (!interfaces.Contains(typeIdentity))
                {
                    interfaces.Add(typeIdentity);
                }
            }

            foreach (var methodDefinitionHandle in typeDefinition.GetMethods())
            {
                var methodDefinition = metadataReader.GetMethodDefinition(methodDefinitionHandle);
                if ((methodDefinition.Attributes & MethodAttributes.Static) == 0 && metadataReader.StringComparer.Equals(methodDefinition.Name, ".ctor"))
                {
                    AddConstructorDependencies(metadataReader, typeDefinition, methodDefinition, dependencies);
                }
            }
        }

        return (interfaces, dependencies.Select(d => new ServiceDependency(d.Key, d.Value)).ToList());
    }

    /// <summary>The interfaces from other assemblies that a class implements, also through base classes in the same assembly.</summary>
    private static IEnumerable<TypeIdentity> ImplementedInterfaces(MetadataReader metadataReader, TypeDefinitionHandle typeDefinitionHandle)
    {
        for (var depth = 0; depth < 64; depth++)
        {
            var typeDefinition = metadataReader.GetTypeDefinition(typeDefinitionHandle);
            foreach (var interfaceImplementationHandle in typeDefinition.GetInterfaceImplementations())
            {
                var interfaceEntityHandle = metadataReader.GetInterfaceImplementation(interfaceImplementationHandle).Interface;
                if (interfaceEntityHandle.Kind == HandleKind.TypeReference
                    && MetadataNames.Identity(metadataReader, (TypeReferenceHandle)interfaceEntityHandle) is { } typeIdentity)
                {
                    yield return typeIdentity;
                }
            }

            var baseTypeEntityHandle = AssemblyInspector.GenericDefinition(metadataReader, typeDefinition.BaseType);
            if (baseTypeEntityHandle.Kind != HandleKind.TypeDefinition || baseTypeEntityHandle.IsNil)
            {
                yield break;
            }

            typeDefinitionHandle = (TypeDefinitionHandle)baseTypeEntityHandle;
        }
    }

    private static void AddConstructorDependencies(
        MetadataReader metadataReader,
        TypeDefinition typeDefinition,
        MethodDefinition methodDefinition,
        Dictionary<TypeIdentity, ServiceDependencyKind> dependencies)
    {
        var signature = methodDefinition.DecodeSignature(ParameterShapeProvider.Instance, null);
        var parameters = methodDefinition.GetParameters()
            .Select(metadataReader.GetParameter)
            .Where(p => p.SequenceNumber > 0)
            .ToDictionary(p => p.SequenceNumber);
        var context = NullableContext(metadataReader, methodDefinition.GetCustomAttributes())
                      ?? TypeNullableContext(metadataReader, typeDefinition);
        for (var i = 0; i < signature.ParameterTypes.Length; i++)
        {
            if (signature.ParameterTypes[i] is not { } parameterShape)
            {
                continue;
            }

            var hasParameter = parameters.TryGetValue(i + 1, out var parameter);
            var nullableFlag = (hasParameter ? NullableFlag(metadataReader, parameter.GetCustomAttributes()) : null) ?? context;
            var kind = parameterShape.IsEnumerable ? ServiceDependencyKind.Many
                : (hasParameter && (parameter.Attributes & ParameterAttributes.HasDefault) != 0) || nullableFlag == Annotated ? ServiceDependencyKind.Optional
                : ServiceDependencyKind.Required;

            // The strictest use wins: Required before Optional before Many
            dependencies[parameterShape.Type] = dependencies.TryGetValue(parameterShape.Type, out var known) && known < kind ? known : kind;
        }
    }

    /// <summary>The nullable context of a type, inherited from the types it is nested in.</summary>
    private static byte? TypeNullableContext(MetadataReader metadataReader, TypeDefinition typeDefinition)
    {
        while (true)
        {
            if (NullableContext(metadataReader, typeDefinition.GetCustomAttributes()) is { } context)
            {
                return context;
            }

            if (!typeDefinition.IsNested)
            {
                return null;
            }

            typeDefinition = metadataReader.GetTypeDefinition(typeDefinition.GetDeclaringType());
        }
    }

    private static byte? NullableContext(MetadataReader metadataReader, CustomAttributeHandleCollection customAttributeHandles)
    {
        return FirstFlag(metadataReader, customAttributeHandles, "NullableContextAttribute");
    }

    private static byte? NullableFlag(MetadataReader metadataReader, CustomAttributeHandleCollection customAttributeHandles)
    {
        return FirstFlag(metadataReader, customAttributeHandles, "NullableAttribute");
    }

    /// <summary>Reads a compiler nullable attribute: a single flag, or an array whose first entry is the outer type's flag.</summary>
    private static byte? FirstFlag(MetadataReader metadataReader, CustomAttributeHandleCollection customAttributeHandles, string attributeName)
    {
        foreach (var customAttributeHandle in customAttributeHandles)
        {
            var customAttribute = metadataReader.GetCustomAttribute(customAttributeHandle);
            if (MetadataNames.AttributeTypeName(metadataReader, customAttribute) != (CompilerServices, attributeName))
            {
                continue;
            }

            return AssemblyAttributeReader.TryRead(attributeName, customAttribute)?.Arguments switch
            {
                [byte flag] => flag,
                [IReadOnlyList<object?> and [byte flag, ..]] => flag,
                _ => null,
            };
        }

        return null;
    }
}
