namespace EByte.Splicer.AspNetCore.Caches;

/// <summary>
/// Removes an unloaded plug-in's types from the process-wide caches of ASP.NET Core and
/// System.Text.Json, which would otherwise keep the plug-in in memory.
/// </summary>
internal static class FrameworkCaches
{
    /// <summary>
    /// Removes the types of plug-ins (collectible assemblies) from all known caches. A step that fails
    /// does not stop the others.
    /// </summary>
    /// <param name="onError">Receives the name of each failed step and its exception.</param>
    public static void RemovePluginTypes(Action<string, Exception> onError)
    {
        HotReloadCaches.Clear(onError);
        Run("ParameterBindingMethodCache", ParameterBindingCacheCleanup.RemovePluginTypes, onError);
        Run("TypeDescriptor", TypeDescriptorCacheCleanup.RemovePluginTypes, onError);
        Run("System.Text.Json accessor cache", JsonAccessorCacheEviction.Schedule, onError);
    }

    /// <summary>Lists the process-wide caches whose internals cannot be found in this framework version.</summary>
    /// <returns>The names of the caches that would not be cleaned.</returns>
    public static IEnumerable<string> MissingTargets()
    {
        if (HotReloadCaches.FindMvcHotReloadService() is null)
        {
            yield return "MVC HotReloadService";
        }

        if (!ParameterBindingCacheCleanup.CanFindCache())
        {
            yield return "ParameterBindingMethodCache";
        }

        if (!TypeDescriptorCacheCleanup.CanFindCaches())
        {
            yield return "TypeDescriptor caches";
        }
    }

    /// <summary>Runs one cleanup step and reports its failure instead of throwing.</summary>
    /// <param name="name">The step's name.</param>
    /// <param name="step">The step.</param>
    /// <param name="onError">Receives the failure.</param>
    public static void Run(string name, Action step, Action<string, Exception> onError)
    {
        try
        {
            step();
        }
        catch (Exception ex)
        {
            onError(name, ex);
        }
    }
}
