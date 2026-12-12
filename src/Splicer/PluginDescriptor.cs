using System.Diagnostics;

namespace Splicer;

/// <summary>
/// Everything Splicer knows about a plug-in folder, derived from the assemblies in it.
/// No configuration file is needed:
/// <list type="bullet">
///   <item>The main assembly is <c>&lt;FolderName&gt;.dll</c>, or else the only assembly in the folder
///         with a public <see cref="IPlugin"/> implementation.</item>
///   <item>A folder without an <see cref="IPlugin"/> implementation but with contract assemblies is
///         a contract package: it only provides contracts that several plug-ins share.</item>
///   <item>The id, key and further metadata come from the main assembly's
///         <see cref="SplicerPluginAttribute"/>, which every plug-in must have. A contract package has
///         no id (<see cref="Guid.Empty"/>); its key is the folder name.</item>
///   <item>Exports are all assemblies in the folder marked with <see cref="SplicerContractAttribute"/>.</item>
///   <item>References are all assemblies referenced from the folder that are not in it.
///         The host matches them against other plug-ins' exports to find the dependencies.</item>
/// </list>
/// </summary>
public sealed record PluginDescriptor
{
    /// <summary>Initializes a descriptor; only Splicer creates them, from a plug-in folder.</summary>
    internal PluginDescriptor()
    {
    }

    /// <summary>
    /// Gets the plug-in's id, which never changes; <see cref="Guid.Empty"/> for a contract package.
    /// No two loaded plug-ins have the same id.
    /// </summary>
    public Guid Id { get; internal init; }

    /// <summary>
    /// Gets the plug-in's programming key, its address and namespace; the folder name for a contract
    /// package. No two loaded plug-ins have the same key, compared case-insensitively.
    /// </summary>
    public string Key { get; internal init; } = "";

    /// <summary>Gets the name shown to users; defaults to the key.</summary>
    public string DisplayName { get; internal init; } = "";

    /// <summary>
    /// Gets the plug-in's version: <see cref="SplicerPluginAttribute.Version"/>, else the main assembly's
    /// informational version, else its assembly version. Null for a contract package.
    /// </summary>
    public string? Version { get; internal init; }

    /// <summary>Gets the path of the plug-in's icon relative to its <c>wwwroot</c> folder, if it has one.</summary>
    public string? Icon { get; internal init; }

    /// <summary>Gets the path of the plug-in's frontend entry module relative to its <c>wwwroot</c> folder, if it has one.</summary>
    public string? FrontendEntry { get; internal init; }

    /// <summary>Gets the full path of the plug-in folder.</summary>
    public string Directory { get; internal init; } = "";

    /// <summary>Gets the full path of the main assembly, or null for a contract package.</summary>
    public string? AssemblyPath { get; internal init; }

    /// <summary>Gets a value indicating whether the folder only provides contracts and has no entry point.</summary>
    public bool IsContractPackage => AssemblyPath is null;

    /// <summary>Gets the contract assemblies this plug-in shares with other plug-ins.</summary>
    public IReadOnlyList<AssemblyIdentity> Exports { get; internal init; } = [];

    /// <summary>
    /// Gets the assemblies the plug-in references but does not ship, with the highest version it was
    /// compiled against. Some of them are other plug-ins' contracts; the rest come from the host.
    /// </summary>
    public IReadOnlyList<AssemblyIdentity> References { get; internal init; } = [];

    /// <summary>
    /// Gets the file the load context resolves private dependencies against: the main assembly, or
    /// the first contract assembly of a contract package.
    /// </summary>
    internal string ResolverAssemblyPath { get; init; } = "";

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
        var dir = PluginPaths.Normalize(pluginDirectory);
        if (!System.IO.Directory.Exists(dir))
        {
            throw new PluginException($"Plug-in folder '{dir}' does not exist.");
        }

        List<AssemblyFacts> assemblies;
        try
        {
            assemblies = ResolveFolderBases(System.IO.Directory.EnumerateFiles(dir, "*.dll")
                .Select(AssemblyInspector.TryRead)
                .OfType<AssemblyFacts>()
                .ToList());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new PluginException($"Plug-in folder '{dir}' cannot be read: {ex.Message}", ex);
        }

        var folderName = Path.GetFileName(dir);
        var contracts = assemblies.Where(a => a.IsContract).ToList();
        var main = FindMainAssembly(dir, folderName, assemblies, hasContracts: contracts.Count > 0);
        var local = assemblies.Select(a => a.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var descriptor = main is null
            ? new PluginDescriptor { Key = folderName, DisplayName = folderName }
            : ReadIdentity(main);

        return descriptor with
        {
            Directory = dir,
            AssemblyPath = main?.Path,
            ResolverAssemblyPath = main?.Path ?? contracts[0].Path,
            Exports = contracts.Select(a => a.Identity).ToList(),
            References = assemblies
                .SelectMany(a => a.References)
                .Where(r => !local.Contains(r.Name))
                .GroupBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.MaxBy(r => r.Version)!)
                .ToList(),
        };
    }

    /// <summary>Reads and checks the main assembly's <see cref="SplicerPluginAttribute"/>.</summary>
    private static PluginDescriptor ReadIdentity(AssemblyFacts main)
    {
        if (main.Plugin is not { } attribute)
        {
            throw new PluginException(
                $"'{main.Path}' has no [assembly: SplicerPlugin] attribute. Every plug-in needs one, for example " +
                $"[assembly: SplicerPlugin(\"{Guid.NewGuid()}\", \"{main.Name}\")] with a new GUID that never changes.");
        }

        if (!Guid.TryParse(attribute.Id, out var id) || id == Guid.Empty)
        {
            throw new PluginException($"'{main.Path}': the plug-in id '{attribute.Id}' is not a GUID, or it is all zeros.");
        }

        if (!PluginKeyFormat.IsValid(attribute.Key))
        {
            throw new PluginException(
                $"'{main.Path}': the plug-in key '{attribute.Key}' is invalid. A key is one or more segments separated by dots, " +
                $"each an ASCII letter followed by ASCII letters or digits, at most {PluginKeyFormat.MaxLength} characters, such as 'EByte.Postgres'.");
        }

        return new PluginDescriptor
        {
            Id = id,
            Key = attribute.Key!,
            DisplayName = string.IsNullOrWhiteSpace(attribute.DisplayName) ? attribute.Key! : attribute.DisplayName,
            Version = attribute.Version ?? main.InformationalVersion ?? main.Identity.Version.ToString(),
            Icon = WebPath(main, nameof(attribute.Icon), attribute.Icon),
            FrontendEntry = WebPath(main, nameof(attribute.FrontendEntry), attribute.FrontendEntry),
        };
    }

    /// <summary>Checks that a path from the attribute stays inside <c>wwwroot</c> and normalizes it to forward slashes.</summary>
    private static string? WebPath(AssemblyFacts main, string name, string? path)
    {
        if (path is null)
        {
            return null;
        }

        var normalized = path.Replace('\\', '/');
        if (normalized.Length == 0 || normalized.StartsWith('/') || Path.IsPathRooted(path) || normalized.Split('/').Any(s => s is "" or "." or ".."))
        {
            throw new PluginException($"'{main.Path}': {name} '{path}' must be a relative path inside wwwroot, such as 'icon.svg'.");
        }

        return normalized;
    }

    /// <summary>
    /// Marks assemblies whose entry class derives from an IPlugin base class in another assembly of
    /// the same folder.
    /// </summary>
    // shortcut: follows one hop between assemblies; chains through three assemblies are not found.
    private static List<AssemblyFacts> ResolveFolderBases(List<AssemblyFacts> assemblies)
    {
        var bases = assemblies.ToDictionary(a => a.Name, a => a.PluginBaseTypes, StringComparer.OrdinalIgnoreCase);
        return assemblies
            .Select(a => !a.HasPluginEntry && a.ExternalBases.Any(b => bases.TryGetValue(b.Assembly, out var types) && types.Contains(b.Type))
                ? a with { HasPluginEntry = true }
                : a)
            .ToList();
    }

    /// <summary>
    /// Warns about classes whose base class comes from outside the folder and outside the framework:
    /// if such a base implements IPlugin, the plug-in is not found and the folder is treated as a
    /// contract package.
    /// </summary>
    private static void WarnAboutUnknownBases(string dir, List<AssemblyFacts> assemblies)
    {
        var local = assemblies.Select(a => a.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unknown = assemblies
            .SelectMany(a => a.ExternalBases)
            .Where(b => !local.Contains(b.Assembly) && !IsFrameworkAssembly(b.Assembly))
            .Select(b => $"{b.Type} ({b.Assembly})")
            .Distinct()
            .ToList();
        if (unknown.Count > 0)
        {
            Trace.TraceWarning(
                $"Splicer: '{dir}' is loaded as a contract package, but it has classes deriving from base classes " +
                $"Splicer cannot inspect: {string.Join(", ", unknown)}. If one of them implements IPlugin, implement " +
                "IPlugin directly on the entry class or ship the base class in the plug-in folder.");
        }
    }

    private static bool IsFrameworkAssembly(string name)
        => name.StartsWith("System", StringComparison.OrdinalIgnoreCase)
           || name.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase)
           || name is "mscorlib" or "netstandard";

    /// <returns>The main assembly, or null if the folder is a contract package.</returns>
    private static AssemblyFacts? FindMainAssembly(string dir, string folderName, List<AssemblyFacts> assemblies, bool hasContracts)
    {
        var candidates = assemblies.Where(a => a.HasPluginEntry).ToList();
        var byFolderName = candidates.FirstOrDefault(a => string.Equals(a.Name, folderName, StringComparison.OrdinalIgnoreCase));
        if (byFolderName is not null)
        {
            return byFolderName;
        }

        // A folder-named assembly that is not a contract but has no visible entry point is almost
        // certainly a plug-in whose entry class Splicer cannot see; do not treat it as a contract package.
        var named = assemblies.FirstOrDefault(a => string.Equals(a.Name, folderName, StringComparison.OrdinalIgnoreCase));
        if (candidates.Count == 0 && named is { IsContract: false })
        {
            throw new PluginException(
                $"'{named.Path}' has no public, non-nested IPlugin implementation that Splicer can find. The entry " +
                "class must implement IPlugin directly or through base classes in the plug-in folder.");
        }

        if (candidates.Count == 0 && hasContracts)
        {
            WarnAboutUnknownBases(dir, assemblies);
            return null;
        }

        return candidates.Count switch
        {
            1 => candidates[0],
            0 => throw new PluginException($"'{dir}' contains neither a public IPlugin implementation nor a contract assembly."),
            _ => throw new PluginException(
                $"Several assemblies in '{dir}' contain an IPlugin implementation " +
                $"({string.Join(", ", candidates.Select(c => c.Name))}). Name the main one like the folder."),
        };
    }
}
