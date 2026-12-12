namespace Splicer.AspNetCore;

/// <summary>
/// Removes an unloaded plug-in's types from the process-wide caches of ASP.NET Core and
/// System.Text.Json, which would otherwise keep the plug-in in memory.
/// </summary>
internal static class FrameworkCaches
{
    /// <summary>Removes the types of plug-ins (collectible assemblies) from all known caches.</summary>
    public static void RemovePluginTypes()
    {
        HotReloadCaches.Clear();
        ParameterBindingCacheCleanup.RemovePluginTypes();
        TypeDescriptorCacheCleanup.RemovePluginTypes();
        JsonAccessorCacheEviction.Schedule();
    }
}
