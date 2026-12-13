using System.Reflection;
using System.Reflection.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer.AspNetCore.Caches;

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
    /// <param name="hostServiceProvider">The application's service provider.</param>
    /// <returns>The service, to be disposed with the application, or null if MVC has none.</returns>
    public static IDisposable? CreateMvcHotReloadService(IServiceProvider hostServiceProvider)
    {
        var type = FindMvcHotReloadService();
        return type is null ? null : ActivatorUtilities.CreateInstance(hostServiceProvider, type) as IDisposable;
    }

    /// <summary>Finds MVC's hot reload service type.</summary>
    /// <returns>The type, or null if this MVC version has none.</returns>
    public static Type? FindMvcHotReloadService()
    {
        return AppDomain.CurrentDomain.GetAssemblies()
            .Append(typeof(ControllerBase).Assembly)
            .Where(a => a.GetName().Name?.StartsWith("Microsoft.AspNetCore.Mvc", StringComparison.Ordinal) == true)
            .Select(a => a.GetType(MvcHotReloadServiceName, throwOnError: false))
            .FirstOrDefault(t => t is not null);
    }

    /// <summary>
    /// Calls <c>ClearCache(Type[]?)</c> on the update handlers of all non-collectible assemblies,
    /// third-party ones included, except the runtime's own: its reflection caches belong to the types
    /// themselves, so a plug-in's go away with the plug-in, and clearing them means calling
    /// <c>GetTypes()</c> on every assembly in the process (over 100 ms) and making every later request
    /// fill them again. A handler that fails does not stop the others.
    /// </summary>
    /// <param name="onError">Receives the handler type and the exception of each failed handler.</param>
    public static void Clear(Action<string, Exception> onError)
    {
        var runtimeAssembly = typeof(object).Assembly;
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsCollectible && !a.IsDynamic && a != runtimeAssembly))
        {
            foreach (var metadataUpdateHandlerAttribute in assembly.GetCustomAttributes<MetadataUpdateHandlerAttribute>())
            {
                try
                {
                    metadataUpdateHandlerAttribute.HandlerType.GetMethod("ClearCache", StaticMembers, [typeof(Type[])])?.Invoke(null, [null]);
                }
                catch (Exception ex)
                {
                    onError(metadataUpdateHandlerAttribute.HandlerType.FullName ?? metadataUpdateHandlerAttribute.HandlerType.Name, ex);
                }
            }
        }
    }
}
