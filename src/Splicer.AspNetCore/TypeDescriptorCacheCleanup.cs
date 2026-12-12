using System.Collections;
using System.ComponentModel;
using System.Reflection;

namespace Splicer.AspNetCore;

/// <summary>
/// Removes plug-in types from the static caches of <see cref="TypeDescriptor"/>, which MVC uses to
/// find type converters for model types.
/// </summary>
/// <remarks>
/// <see cref="TypeDescriptor.Refresh(Assembly)"/> does not remove every entry (constructed generic
/// types, for example), so the type-keyed dictionaries of <see cref="TypeDescriptor"/> and of all
/// its registered providers are cleaned through reflection. If a future version changes them,
/// this does nothing, and the integration tests show the leak.
/// </remarks>
internal static class TypeDescriptorCacheCleanup
{
    private const BindingFlags StaticFields = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    /// <summary>Removes the entries for plug-in types.</summary>
    public static void RemovePluginTypes()
    {
        foreach (var field in typeof(TypeDescriptor).GetFields(StaticFields))
        {
            if (field.GetValue(null) is not IDictionary table)
            {
                continue;
            }

            if (TypeKeyedCaches.IsKeyedByType(field.FieldType))
            {
                TypeKeyedCaches.RemoveCollectibleKeys(table);
                continue;
            }

            // The provider table: each value is a chain of nodes, each with a provider whose type
            // data cache is keyed by type.
            foreach (var node in table.Values.Cast<object?>().ToList())
            {
                CleanNodeChain(node);
            }
        }
    }

    private static void CleanNodeChain(object? node)
    {
        for (var depth = 0; node is not null && depth < 32; depth++)
        {
            var nodeType = node.GetType();
            if (nodeType.GetField("Provider", InstanceFields)?.GetValue(node) is { } provider)
            {
                TypeKeyedCaches.RemoveCollectibleKeysFromFields(provider);
            }

            node = nodeType.GetField("Next", InstanceFields)?.GetValue(node);
        }
    }
}
