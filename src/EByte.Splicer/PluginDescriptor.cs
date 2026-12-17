using System.Diagnostics;
using EByte.Splicer.Loading;
using EByte.Splicer.Metadata;

namespace EByte.Splicer;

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

    /// <summary>
    /// Gets a short description of the plug-in for users: <see cref="SplicerPluginAttribute.Description"/>,
    /// else the main assembly's <see cref="System.Reflection.AssemblyDescriptionAttribute"/>
    /// (<c>&lt;Description&gt;</c> in the project file). Null if neither is set, and for a contract package.
    /// </summary>
    public string? Description { get; internal init; }

    /// <summary>
    /// Gets the plug-in's authors, several separated by commas as in NuGet:
    /// <see cref="SplicerPluginAttribute.Authors"/>, else the main assembly's
    /// <see cref="System.Reflection.AssemblyCompanyAttribute"/> (<c>&lt;Authors&gt;</c> or <c>&lt;Company&gt;</c>
    /// in the project file). A company equal to the assembly name is ignored: that is the .NET SDK's
    /// default when neither property is set. Null if nothing is set, and for a contract package.
    /// </summary>
    public string? Authors { get; internal init; }

    /// <summary>
    /// Gets the attributes of the main assembly, read from its metadata, for host integrations that
    /// read their own attributes. Empty for a contract package.
    /// </summary>
    public IReadOnlyList<AssemblyAttributeData> AssemblyAttributes { get; internal init; } = [];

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
    /// Gets the interfaces from other assemblies that the non-abstract classes of the main assembly
    /// implement, directly or through base classes in the main assembly, read without loading it. Hosts
    /// use it to see which services a plug-in provides before loading it. Generic interfaces are left
    /// out. Empty for a contract package.
    /// </summary>
    public IReadOnlyList<TypeIdentity> ImplementedInterfaces { get; internal init; } = [];

    /// <summary>
    /// Gets the services that the public constructors of the main assembly's non-abstract classes take,
    /// read without loading it: parameters whose type is a class or interface from another assembly, or an
    /// <see cref="IEnumerable{T}"/> of one. A service that another public constructor of the same class
    /// leaves out is optional; across classes the strictest use wins. Hosts use it to see which services a plug-in needs before
    /// loading it. Services fetched in other ways, such as from an <see cref="IServiceProvider"/>, are not
    /// seen. Empty for a contract package.
    /// </summary>
    public IReadOnlyList<ServiceDependency> ServiceDependencies { get; internal init; } = [];

    /// <summary>
    /// Gets the public interfaces of the folder's contract assemblies (<see cref="Exports"/>) with their
    /// attributes, so a host can find interfaces it marks with its own attributes without loading them.
    /// </summary>
    public IReadOnlyList<ContractTypeData> ContractTypes { get; internal init; } = [];

    /// <summary>
    /// Gets the file the load context resolves private dependencies against: the main assembly, or
    /// the first contract assembly of a contract package.
    /// </summary>
    internal string ResolverAssemblyPath { get; init; } = "";

    /// <summary>Checks whether this plug-in exports an assembly.</summary>
    /// <param name="assemblyName">The assembly's simple name.</param>
    /// <returns>True if the assembly is one of the exports.</returns>
    internal bool ExportsAssembly(string assemblyName)
    {
        return Exports.Any(e => string.Equals(e.Name, assemblyName, StringComparison.OrdinalIgnoreCase));
    }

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
        var local = assemblies.Select(a => a.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var mainAssemblyFacts = FindMainAssembly(dir, folderName, assemblies, local, hasContracts: contracts.Count > 0);
        var pluginDescriptor = mainAssemblyFacts is null
            ? ContractPackageIdentity(dir, folderName)
            : PluginIdentityReader.Read(mainAssemblyFacts);

        return pluginDescriptor with
        {
            ImplementedInterfaces = mainAssemblyFacts?.ImplementedInterfaces ?? [],
            ServiceDependencies = mainAssemblyFacts?.ServiceDependencies ?? [],
            ContractTypes = contracts.SelectMany(a => a.ContractTypes).ToList(),
            Directory = dir,
            AssemblyPath = mainAssemblyFacts?.Path,
            ResolverAssemblyPath = mainAssemblyFacts?.Path ?? contracts[0].Path,
            Exports = contracts.Select(a => a.Identity).ToList(),
            References = assemblies
                .SelectMany(a => a.References)
                .Where(r => !local.Contains(r.Name))
                .GroupBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.MaxBy(r => r.Version)!)
                .ToList(),
        };
    }

    /// <summary>
    /// Marks assemblies whose entry class derives from an IPlugin base class in another assembly of
    /// the same folder.
    /// </summary>
    // shortcut: follows one hop between assemblies; chains through three assemblies are not found.
    private static List<AssemblyFacts> ResolveFolderBases(List<AssemblyFacts> assemblies)
    {
        // The load context resolves assemblies by name, so a second file with the same name (such as a
        // backup copy) could never be loaded and would make it unclear which one is meant
        if (assemblies.GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } same)
        {
            throw new PluginException(
                $"Several files in the plug-in folder contain the assembly '{same.Key}': {string.Join(", ", same.Select(a => a.Path))}. Remove all but one.");
        }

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
    private static void WarnAboutUnknownBases(string dir, List<AssemblyFacts> assemblies, HashSet<string> local)
    {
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

    /// <summary>The identity of a contract package: no id, the folder name as key.</summary>
    private static PluginDescriptor ContractPackageIdentity(string dir, string folderName)
    {
        if (!PluginKeyFormat.IsValid(folderName))
        {
            Trace.TraceWarning(
                $"Splicer: the contract package '{dir}' gets its folder name as key, but '{folderName}' is not a valid plug-in key " +
                "(segments separated by dots, each an ASCII letter followed by ASCII letters or digits). Rename the folder.");
        }

        return new PluginDescriptor { Key = folderName, DisplayName = folderName };
    }

    private static bool IsFrameworkAssembly(string name)
    {
        return name.StartsWith("System", StringComparison.OrdinalIgnoreCase)
               || name.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase)
               || name is "mscorlib" or "netstandard";
    }

    /// <returns>The main assembly, or null if the folder is a contract package.</returns>
    private static AssemblyFacts? FindMainAssembly(string dir, string folderName, List<AssemblyFacts> assemblies, HashSet<string> local, bool hasContracts)
    {
        var candidates = assemblies.Where(a => a.HasPluginEntry).ToList();
        var byFolderNameAssemblyFacts = candidates.FirstOrDefault(a => string.Equals(a.Name, folderName, StringComparison.OrdinalIgnoreCase));
        if (byFolderNameAssemblyFacts is not null)
        {
            return byFolderNameAssemblyFacts;
        }

        // A folder-named assembly that is not a contract but has no visible entry point is almost
        // certainly a plug-in whose entry class Splicer cannot see; do not treat it as a contract package.
        var namedAssemblyFacts = assemblies.FirstOrDefault(a => string.Equals(a.Name, folderName, StringComparison.OrdinalIgnoreCase));
        if (candidates.Count == 0 && namedAssemblyFacts is { IsContract: false })
        {
            throw new PluginException(
                $"'{namedAssemblyFacts.Path}' has no public, non-nested IPlugin implementation that Splicer can find. The entry " +
                "class must implement IPlugin directly or through base classes in the plug-in folder.");
        }

        if (candidates.Count == 0 && hasContracts)
        {
            WarnAboutUnknownBases(dir, assemblies, local);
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
