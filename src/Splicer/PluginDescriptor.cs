namespace Splicer;

/// <summary>
/// Everything Splicer knows about a plug-in folder, derived from the assemblies in it.
/// No configuration file is needed:
/// <list type="bullet">
///   <item>The main assembly is <c>&lt;FolderName&gt;.dll</c>, or else the only assembly in the folder
///         with a public <see cref="IPlugin"/> implementation.</item>
///   <item>A folder without an <see cref="IPlugin"/> implementation but with contract assemblies is
///         a contract package: it only provides contracts that several plug-ins share.</item>
///   <item>The id is the main assembly's name (the folder name for a contract package), unless the
///         main assembly has <see cref="SplicerPluginAttribute"/>.</item>
///   <item>Exports are all assemblies in the folder marked with <see cref="SplicerContractAttribute"/>.</item>
///   <item>References are all assemblies referenced from the folder that are not in it.
///         The host matches them against other plug-ins' exports to find the dependencies.</item>
/// </list>
/// </summary>
public sealed record PluginDescriptor
{
    /// <summary>Gets the plug-in's unique id.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the full path of the plug-in folder.</summary>
    public required string Directory { get; init; }

    /// <summary>Gets the full path of the main assembly, or null for a contract package.</summary>
    public required string? AssemblyPath { get; init; }

    /// <summary>Gets a value indicating whether the folder only provides contracts and has no entry point.</summary>
    public bool IsContractPackage => AssemblyPath is null;

    /// <summary>Gets the contract assemblies this plug-in shares with other plug-ins.</summary>
    public required IReadOnlyList<AssemblyIdentity> Exports { get; init; }

    /// <summary>
    /// Gets the assemblies the plug-in references but does not ship, with the highest version it was
    /// compiled against. Some of them are other plug-ins' contracts; the rest come from the host.
    /// </summary>
    public required IReadOnlyList<AssemblyIdentity> References { get; init; }

    /// <summary>Checks whether this plug-in exports an assembly.</summary>
    /// <param name="assemblyName">The assembly's simple name.</param>
    /// <returns>True if the assembly is one of the exports.</returns>
    internal bool ExportsAssembly(string assemblyName)
        => Exports.Any(e => string.Equals(e.Name, assemblyName, StringComparison.OrdinalIgnoreCase));

    /// <summary>Inspects a plug-in folder without loading any of its assemblies.</summary>
    /// <param name="pluginDirectory">The plug-in folder.</param>
    /// <returns>The descriptor.</returns>
    /// <exception cref="PluginException">The folder contains neither a plug-in nor contracts.</exception>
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
        var exports = assemblies.Where(a => a.IsContract).Select(a => a.Identity).ToList();
        var main = FindMainAssembly(dir, folderName, assemblies, hasContracts: exports.Count > 0);
        var local = assemblies.Select(a => a.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return new PluginDescriptor
        {
            Id = main?.PluginId ?? main?.Name ?? folderName,
            Directory = dir,
            AssemblyPath = main?.Path,
            Exports = exports,
            References = assemblies
                .SelectMany(a => a.References)
                .Where(r => !local.Contains(r.Name))
                .GroupBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.MaxBy(r => r.Version)!)
                .ToList(),
        };
    }

    /// <returns>The main assembly, or null if the folder is a contract package.</returns>
    private static AssemblyFacts? FindMainAssembly(string dir, string folderName, List<AssemblyFacts> assemblies, bool hasContracts)
    {
        var candidates = assemblies.Where(a => a.HasPluginEntry).ToList();
        var byFolderName = candidates.FirstOrDefault(a => string.Equals(a.Name, folderName, StringComparison.OrdinalIgnoreCase));
        if (byFolderName is not null)
        {
            return byFolderName;
        }

        return candidates.Count switch
        {
            1 => candidates[0],
            0 when hasContracts => null,
            0 => throw new PluginException($"'{dir}' contains neither a public IPlugin implementation nor a contract assembly."),
            _ => throw new PluginException(
                $"Several assemblies in '{dir}' contain an IPlugin implementation " +
                $"({string.Join(", ", candidates.Select(c => c.Name))}). Name the main one like the folder."),
        };
    }
}
