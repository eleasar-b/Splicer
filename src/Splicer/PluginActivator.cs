using System.Reflection;

namespace Splicer;

/// <summary>Finds and creates a plug-in's <see cref="IPlugin"/> entry point.</summary>
internal static class PluginActivator
{
    /// <summary>Creates the single public <see cref="IPlugin"/> implementation of an assembly.</summary>
    /// <param name="assembly">The plug-in's main assembly.</param>
    /// <returns>The new plug-in instance.</returns>
    /// <exception cref="PluginException">There is no or more than one implementation.</exception>
    public static IPlugin CreateEntryPoint(Assembly assembly)
    {
        var candidates = assembly.GetExportedTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IPlugin).IsAssignableFrom(t))
            .ToList();

        var entryType = candidates.Count switch
        {
            1 => candidates[0],
            0 => throw new PluginException($"'{assembly.GetName().Name}' contains no public IPlugin implementation."),
            _ => throw new PluginException($"'{assembly.GetName().Name}' contains more than one IPlugin implementation."),
        };

        return (IPlugin)Activator.CreateInstance(entryType)!;
    }
}
