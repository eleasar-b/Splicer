using System.Collections;
using System.Reflection;

namespace EByte.Splicer.AspNetCore.Caches;

/// <summary>
/// Removes plug-in types from the cache in which ASP.NET Core remembers how to bind each parameter type.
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
        foreach (var cacheType in CacheTypes())
        {
            foreach (var instance in Instances(cacheType))
            {
                RemovePluginTypes(instance);
            }
        }
    }

    /// <summary>Checks that the cache can be found: a loaded cache type with type-keyed dictionaries.</summary>
    /// <returns>True if the cleanup has something to work on.</returns>
    public static bool CanFindCache()
    {
        return CacheTypes().Any(t => t.GetFields(InstanceFields).Any(f => TypeKeyedCaches.IsKeyedByType(f.FieldType)));
    }

    private static IEnumerable<Type> CacheTypes()
    {
        return AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => a.GetName().Name?.StartsWith("Microsoft.AspNetCore.", StringComparison.Ordinal) == true)
            .Select(a => a.GetType(CacheTypeName, throwOnError: false))
            .OfType<Type>();
    }

    /// <summary>The cache's singletons, from its static fields and properties of the cache type or of <c>Lazy</c> of it.</summary>
    private static HashSet<object> Instances(Type cacheType)
    {
        var lazyType = typeof(Lazy<>).MakeGenericType(cacheType);
        var isValueCreatedPropertyInfo = lazyType.GetProperty(nameof(Lazy<object>.IsValueCreated))!;
        var lazyValuePropertyInfo = lazyType.GetProperty(nameof(Lazy<object>.Value))!;
        var instances = new HashSet<object>(ReferenceEqualityComparer.Instance);

        foreach (var fieldInfo in cacheType.GetFields(StaticMembers))
        {
            var value = fieldInfo.GetValue(null);
            if (fieldInfo.FieldType == cacheType && value is not null)
            {
                instances.Add(value);
            }
            else if (fieldInfo.FieldType == lazyType && value is not null && (bool)isValueCreatedPropertyInfo.GetValue(value)!)
            {
                instances.Add(lazyValuePropertyInfo.GetValue(value)!);
            }
        }

        foreach (var propertyInfo in cacheType.GetProperties(StaticMembers).Where(p => p.PropertyType == cacheType && p.GetIndexParameters().Length == 0))
        {
            if (propertyInfo.GetValue(null) is { } value)
            {
                instances.Add(value);
            }
        }

        return instances;
    }

    /// <summary>Removes the plug-in types from every dictionary keyed by <see cref="Type"/>.</summary>
    private static void RemovePluginTypes(object cache)
    {
        foreach (var fieldInfo in cache.GetType().GetFields(InstanceFields))
        {
            if (TypeKeyedCaches.IsKeyedByType(fieldInfo.FieldType) && fieldInfo.GetValue(cache) is IDictionary dictionary)
            {
                TypeKeyedCaches.RemoveCollectibleKeys(dictionary);
            }
        }
    }
}
