using System.Reflection;

namespace EByte.Splicer.Loading;

/// <summary>Finds and creates a plug-in's <see cref="IPlugin"/> entry point.</summary>
internal static class PluginActivator
{
    /// <summary>Creates the entry point of a plug-in, or a stand-in for a contract package.</summary>
    /// <param name="pluginDescriptor">The plug-in.</param>
    /// <param name="pluginLoadContext">The plug-in's load context.</param>
    /// <returns>The new plug-in instance.</returns>
    /// <exception cref="PluginException">There is no or more than one implementation.</exception>
    public static IPlugin Create(PluginDescriptor pluginDescriptor, PluginLoadContext pluginLoadContext)
    {
        return pluginDescriptor.IsContractPackage
            ? new ContractPackage()
            : CreateEntryPoint(pluginLoadContext.LoadMainAssembly());
    }

    /// <summary>Creates the single public <see cref="IPlugin"/> implementation of an assembly.</summary>
    /// <param name="assembly">The plug-in's main assembly.</param>
    /// <returns>The new plug-in instance.</returns>
    /// <exception cref="PluginException">There is no or more than one implementation.</exception>
    private static IPlugin CreateEntryPoint(Assembly assembly)
    {
        var candidates = assembly.GetExportedTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false, IsNested: false } && typeof(IPlugin).IsAssignableFrom(t))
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
