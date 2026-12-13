using System.Collections;
using System.ComponentModel;
using System.Reflection;

namespace EByte.Splicer.AspNetCore.Caches;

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
        foreach (var fieldInfo in typeof(TypeDescriptor).GetFields(StaticFields))
        {
            if (fieldInfo.GetValue(null) is not IDictionary tableDictionary)
            {
                continue;
            }

            if (TypeKeyedCaches.IsKeyedByType(fieldInfo.FieldType))
            {
                TypeKeyedCaches.RemoveCollectibleKeys(tableDictionary);
                continue;
            }

            // The provider table: each value is a chain of nodes, each with a provider whose type
            // data cache is keyed by type.
            foreach (var node in Snapshot(tableDictionary))
            {
                CleanNodeChain(node);
            }
        }
    }

    /// <summary>
    /// Checks that the caches can be found: type-keyed tables and the provider table's node chain.
    /// Since .NET 11, <see cref="TypeDescriptor"/> keeps its per-type data in tables that drop
    /// collectible types on their own (<c>CollectibleKeyConcurrentHashtable</c>); nothing needs cleaning then.
    /// </summary>
    /// <returns>True if the cleanup has something to work on, or the framework does not need it.</returns>
    public static bool CanFindCaches()
    {
        if (DropsCollectibleTypesItself())
        {
            return true;
        }

        var tables = typeof(TypeDescriptor).GetFields(StaticFields).Where(f => typeof(IDictionary).IsAssignableFrom(f.FieldType)).ToList();
        var nodes = tables.Select(f => f.GetValue(null)).OfType<IDictionary>().Where(t => !TypeKeyedCaches.IsKeyedByType(t.GetType()))
            .SelectMany(Snapshot).OfType<object>();
        return tables.Any(f => TypeKeyedCaches.IsKeyedByType(f.FieldType))
               && nodes.Any(n => n.GetType().GetField("Provider", InstanceFields) is not null && n.GetType().GetField("Next", InstanceFields) is not null);
    }

    /// <summary>
    /// True if all type-keyed caches of <see cref="TypeDescriptor"/> and of its reflection-based
    /// provider are collectible-key tables (.NET 11 and later).
    /// </summary>
    private static bool DropsCollectibleTypesItself()
    {
        var providerType = typeof(TypeDescriptor).Assembly.GetType("System.ComponentModel.ReflectTypeDescriptionProvider");
        var ownTables = typeof(TypeDescriptor).GetFields(StaticFields).Where(f => TypeKeyedCaches.IsKeyedByType(f.FieldType)).ToList();
        var providerTables = providerType?.GetFields(InstanceFields).Where(f => TypeKeyedCaches.IsKeyedByType(f.FieldType)).ToList() ?? [];
        return ownTables.Count > 0
               && providerTables.Count > 0
               && ownTables.Concat(providerTables).All(f => f.FieldType.Name.StartsWith("CollectibleKey", StringComparison.Ordinal));
    }

    /// <summary>
    /// Copies a table's values. The provider table is a plain <see cref="Hashtable"/> that
    /// <see cref="TypeDescriptor"/> changes under its own lock, so a concurrent change can break the
    /// enumeration; it is then retried.
    /// </summary>
    private static List<object?> Snapshot(IDictionary tableDictionary)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return tableDictionary.Values.Cast<object?>().ToList();
            }
            catch (InvalidOperationException) when (attempt < 5)
            {
                Thread.Yield();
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
