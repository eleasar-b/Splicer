using System.Collections;
using System.Reflection;

namespace Splicer.AspNetCore;

/// <summary>
/// Removes plug-in types from the cache in which Minimal APIs remember how to bind each parameter type.
/// </summary>
/// <remarks>
/// ASP.NET Core keeps a process-wide <c>ParameterBindingMethodCache</c> (a copy of it in several of
/// its assemblies) with one entry per parameter type it has seen, plug-in types included, and has no
/// API to clear it. This class removes the entries for types from collectible assemblies through
/// reflection; they are rebuilt when needed. If a future ASP.NET Core version changes the cache, this
/// does nothing, and the integration tests show the leak.
/// </remarks>
internal static class ParameterBindingCacheCleanup
{
    private const string CacheTypeName = "Microsoft.AspNetCore.Http.ParameterBindingMethodCache";
    private const BindingFlags StaticMembers = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>Removes the entries for plug-in types from every loaded copy of the cache.</summary>
    public static void RemovePluginTypes()
    {
        var assemblies = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => a.GetName().Name?.StartsWith("Microsoft.AspNetCore.", StringComparison.Ordinal) == true);
        foreach (var cacheType in assemblies.Select(a => a.GetType(CacheTypeName, throwOnError: false)).OfType<Type>())
        {
            foreach (var instance in Instances(cacheType))
            {
                RemovePluginTypes(instance);
            }
        }
    }

    /// <summary>The cache's singletons, from its static fields and properties of the cache type or of <c>Lazy</c> of it.</summary>
    private static HashSet<object> Instances(Type cacheType)
    {
        var lazyType = typeof(Lazy<>).MakeGenericType(cacheType);
        var isValueCreated = lazyType.GetProperty(nameof(Lazy<object>.IsValueCreated))!;
        var lazyValue = lazyType.GetProperty(nameof(Lazy<object>.Value))!;
        var instances = new HashSet<object>(ReferenceEqualityComparer.Instance);

        foreach (var field in cacheType.GetFields(StaticMembers))
        {
            var value = field.GetValue(null);
            if (field.FieldType == cacheType && value is not null)
            {
                instances.Add(value);
            }
            else if (field.FieldType == lazyType && value is not null && (bool)isValueCreated.GetValue(value)!)
            {
                instances.Add(lazyValue.GetValue(value)!);
            }
        }

        foreach (var property in cacheType.GetProperties(StaticMembers).Where(p => p.PropertyType == cacheType && p.GetIndexParameters().Length == 0))
        {
            if (property.GetValue(null) is { } value)
            {
                instances.Add(value);
            }
        }

        return instances;
    }

    /// <summary>Removes the plug-in types from every dictionary keyed by <see cref="Type"/>.</summary>
    private static void RemovePluginTypes(object cache)
    {
        foreach (var field in cache.GetType().GetFields(InstanceFields))
        {
            if (field.GetValue(cache) is not IDictionary dictionary || !IsKeyedByType(field.FieldType))
            {
                continue;
            }

            // Concurrent dictionaries can be enumerated and changed at the same time.
            foreach (var key in dictionary.Keys.Cast<Type>().Where(CollectibleTypes.Involves).ToList())
            {
                dictionary.Remove(key);
            }
        }
    }

    private static bool IsKeyedByType(Type dictionaryType)
        => dictionaryType.IsConstructedGenericType && dictionaryType.GenericTypeArguments[0] == typeof(Type);
}
