using System.Collections.Immutable;
using System.Reflection.Metadata;

namespace EByte.Splicer.Metadata;

/// <summary>Turns an assembly attribute from metadata into a <see cref="AssemblyAttributeData"/>.</summary>
internal static class AssemblyAttributeReader
{
    /// <summary>Decodes an attribute's arguments.</summary>
    /// <param name="typeName">The attribute's full type name.</param>
    /// <param name="customAttribute">The attribute.</param>
    /// <returns>The attribute, or null if its arguments cannot be decoded.</returns>
    public static AssemblyAttributeData? TryRead(string typeName, CustomAttribute customAttribute)
    {
        CustomAttributeValue<string> value;
        try
        {
            value = customAttribute.DecodeValue(AttributeArgumentTypeProvider.Instance);
        }
        catch (BadImageFormatException)
        {
            // Such as an enum argument whose underlying type is not int: skipped, it must not fail the load.
            return null;
        }

        var named = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var argument in value.NamedArguments)
        {
            if (argument.Name is { } name)
            {
                named[name] = ToPlainValue(argument.Value);
            }
        }

        return new AssemblyAttributeData(typeName, value.FixedArguments.Select(a => ToPlainValue(a.Value)).ToArray(), named);
    }

    private static object? ToPlainValue(object? value)
    {
        return value is ImmutableArray<CustomAttributeTypedArgument<string>> array ? array.Select(a => ToPlainValue(a.Value)).ToArray() : value;
    }
}
