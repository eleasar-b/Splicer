using System.Collections;
using System.Reflection;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer.AspNetCore.Caches;

/// <summary>
/// Clears MVC caches that remember plug-in types and that even MVC's hot reload support leaves alone.
/// </summary>
/// <remarks>
/// The caches are private fields of MVC's services, so this uses reflection. Each one is cleared
/// completely and rebuilt on demand. If a future MVC version renames a field, this does nothing for
/// it; <see cref="MissingTargets"/> reports that, and the integration tests show the leak.
/// </remarks>
/// <param name="hostServiceProvider">The application's service provider.</param>
internal sealed class MvcCaches(IServiceProvider hostServiceProvider)
{
    private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>The caches: a service type and the path of fields to each of its cache dictionaries.</summary>
    private static readonly (Type Service, string[] Paths)[] _caches =
    [
        (typeof(IModelBinderFactory), ["_cache"]),
        (typeof(IObjectModelValidator), ["_validatorCache._cacheEntries"]),
    ];

    /// <summary>Clears all known caches.</summary>
    public void Clear()
    {
        foreach (var (serviceType, paths) in _caches)
        {
            if (hostServiceProvider.GetService(serviceType) is not { } service)
            {
                continue;
            }

            foreach (var path in paths)
            {
                if (Follow(service, path) is IDictionary cacheDictionary)
                {
                    cacheDictionary.Clear();
                }
            }
        }
    }

    /// <summary>Lists the caches that cannot be found, e.g. because a new MVC version renamed a field.</summary>
    /// <returns>One entry per missing cache, such as <c>IModelBinderFactory._cache</c>.</returns>
    public IEnumerable<string> MissingTargets()
    {
        return _caches
            .SelectMany(c => c.Paths.Select(path => (c.Service, Path: path)))
            .Where(c => hostServiceProvider.GetService(c.Service) is not { } service || Follow(service, c.Path) is not IDictionary)
            .Select(c => $"{c.Service.Name}.{c.Path}");
    }

    /// <summary>Follows a dotted path of private fields, e.g. <c>_validatorCache._cacheEntries</c>.</summary>
    private static object? Follow(object start, string path)
    {
        object? current = start;
        foreach (var name in path.Split('.'))
        {
            current = current is null ? null : FindField(current.GetType(), name)?.GetValue(current);
        }

        return current;
    }

    /// <summary>Finds a field in a type or its base types (private fields of base types are not inherited).</summary>
    private static FieldInfo? FindField(Type? type, string name)
    {
        for (; type is not null; type = type.BaseType)
        {
            if (type.GetField(name, InstanceFields | BindingFlags.DeclaredOnly) is { } fieldInfo)
            {
                return fieldInfo;
            }
        }

        return null;
    }
}
