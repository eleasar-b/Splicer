namespace EByte.Splicer;

/// <summary>
/// An assembly attribute of a plug-in's main assembly, read from its metadata without loading the
/// assembly. Host integrations use it to read their own attributes, such as the ASP.NET Core
/// integration's <c>[assembly: SplicerWebPlugin]</c>, without Splicer knowing them. The attributes of
/// contract interfaces in <see cref="PluginDescriptor.ContractTypes"/> use it too.
/// </summary>
/// <remarks>
/// Values are plain data, so holding them never keeps a plug-in in memory: strings, <see cref="bool"/>,
/// <see cref="char"/> and numbers as their own type, enums as their underlying value (read as
/// <see cref="int"/>), <see cref="Type"/> arguments as the type name stored in the metadata, and arrays as
/// <see cref="IReadOnlyList{T}"/> of such values.
/// </remarks>
public sealed class AssemblyAttributeData
{
    internal AssemblyAttributeData(string typeName, IReadOnlyList<object?> arguments, IReadOnlyDictionary<string, object?> namedArguments)
    {
        TypeName = typeName;
        Arguments = arguments;
        NamedArguments = namedArguments;
    }

    /// <summary>Gets the attribute's full type name, such as <c>EByte.Splicer.AspNetCore.SplicerWebPluginAttribute</c>.</summary>
    public string TypeName { get; }

    /// <summary>Gets the constructor arguments, in order.</summary>
    public IReadOnlyList<object?> Arguments { get; }

    /// <summary>Gets the properties and fields that were set, by name.</summary>
    public IReadOnlyDictionary<string, object?> NamedArguments { get; }
}
