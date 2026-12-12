using System.Reflection;
using System.Reflection.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Splicer.AspNetCore;

/// <summary>
/// Clears the caches that .NET hot reload clears: every <see cref="MetadataUpdateHandlerAttribute"/>
/// handler of the loaded framework assemblies gets its <c>ClearCache</c> call, just as <c>dotnet watch</c>
/// does after a code change. The caches are rebuilt on demand, so this costs a little time on the
/// next requests and nothing else.
/// </summary>
internal static class HotReloadCaches
{
    private const BindingFlags StaticMembers = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const string MvcHotReloadServiceName = "Microsoft.AspNetCore.Mvc.HotReload.HotReloadService";

    /// <summary>
    /// Creates MVC's own hot reload service, which clears MVC's model metadata and controller property
    /// caches when <see cref="Clear"/> runs. MVC registers it only while hot reload is enabled
    /// (<c>dotnet watch</c>), so it usually does not exist.
    /// </summary>
    /// <param name="hostServices">The application's service provider.</param>
    /// <returns>The service, to be disposed with the application, or null if MVC has none.</returns>
    public static IDisposable? CreateMvcHotReloadService(IServiceProvider hostServices)
    {
        var type = AppDomain.CurrentDomain.GetAssemblies()
            .Append(typeof(ControllerBase).Assembly)
            .Where(a => a.GetName().Name?.StartsWith("Microsoft.AspNetCore.Mvc", StringComparison.Ordinal) == true)
            .Select(a => a.GetType(MvcHotReloadServiceName, throwOnError: false))
            .FirstOrDefault(t => t is not null);
        return type is null ? null : ActivatorUtilities.CreateInstance(hostServices, type) as IDisposable;
    }

    /// <summary>Calls <c>ClearCache(Type[]?)</c> on the update handlers of all non-collectible assemblies.</summary>
    public static void Clear()
    {
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsCollectible && !a.IsDynamic))
        {
            foreach (var attribute in assembly.GetCustomAttributes<MetadataUpdateHandlerAttribute>())
            {
                attribute.HandlerType.GetMethod("ClearCache", StaticMembers, [typeof(Type[])])?.Invoke(null, [null]);
            }
        }
    }
}
