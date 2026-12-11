namespace Splicer;

/// <summary>
/// Everything Splicer knows about a plug-in folder, derived from the assemblies in it.
/// No configuration file is needed:
/// <list type="bullet">
///   <item>The main assembly is <c>&lt;FolderName&gt;.dll</c>, or else the only assembly in the folder
///         with a public <see cref="IPlugin"/> implementation.</item>
///   <item>The id is the main assembly's name, unless it has <see cref="SplicerPluginAttribute"/>.</item>
///   <item>Exports are all assemblies in the folder marked with <see cref="SplicerContractAttribute"/>.</item>
///   <item>Required contracts are all assemblies referenced from the folder that are not in it.
///         The host matches them against other plug-ins' exports to find the dependencies.</item>
/// </list>
/// </summary>
public sealed record PluginDescriptor
{
    /// <summary>Gets the plug-in's unique id.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the full path of the plug-in folder.</summary>
    public required string Directory { get; init; }

    /// <summary>Gets the full path of the main assembly.</summary>
    public required string AssemblyPath { get; init; }

    /// <summary>Gets the names of the contract assemblies this plug-in shares with other plug-ins.</summary>
    public required IReadOnlyList<string> Exports { get; init; }

    /// <summary>
    /// Gets the names of assemblies the plug-in references but does not ship. Some of them are other
    /// plug-ins' contracts; the rest come from the host or the framework.
    /// </summary>
    public required IReadOnlyList<string> References { get; init; }

    /// <summary>Inspects a plug-in folder without loading any of its assemblies.</summary>
    /// <param name="pluginDirectory">The plug-in folder.</param>
    /// <returns>The descriptor.</returns>
    /// <exception cref="PluginException">The folder does not contain a plug-in.</exception>
    internal static PluginDescriptor Read(string pluginDirectory)
    {
        var dir = Path.GetFullPath(pluginDirectory);
        if (!System.IO.Directory.Exists(dir))
        {
            throw new PluginException($"Plug-in folder '{dir}' does not exist.");
        }

        var assemblies = System.IO.Directory.EnumerateFiles(dir, "*.dll")
            .Select(AssemblyInspector.TryRead)
            .OfType<AssemblyFacts>()
            .ToList();

        var folderName = Path.GetFileName(dir);
        var candidates = assemblies.Where(a => a.HasPluginEntry).ToList();
        var main = candidates.FirstOrDefault(a => string.Equals(a.Name, folderName, StringComparison.OrdinalIgnoreCase))
            ?? candidates.Count switch
            {
                1 => candidates[0],
                0 => throw new PluginException($"No assembly in '{dir}' contains a public IPlugin implementation."),
                _ => throw new PluginException(
                    $"Several assemblies in '{dir}' contain an IPlugin implementation " +
                    $"({string.Join(", ", candidates.Select(c => c.Name))}). Name the main one like the folder."),
            };

        var local = assemblies.Select(a => a.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return new PluginDescriptor
        {
            Id = main.PluginId ?? main.Name,
            Directory = dir,
            AssemblyPath = main.Path,
            Exports = assemblies.Where(a => a.IsContract).Select(a => a.Name).ToList(),
            References = assemblies
                .SelectMany(a => a.References)
                .Where(r => !local.Contains(r))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList(),
        };
    }
}
