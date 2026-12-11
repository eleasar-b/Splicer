namespace Splicer;

/// <summary>What Splicer knows about one assembly file, read from its metadata.</summary>
/// <param name="Name">The assembly's simple name.</param>
/// <param name="Path">Full path of the file.</param>
/// <param name="IsContract">True if the assembly has <see cref="SplicerContractAttribute"/>.</param>
/// <param name="PluginId">The id from <see cref="SplicerPluginAttribute"/>, if present.</param>
/// <param name="HasPluginEntry">True if the assembly has a public <see cref="IPlugin"/> class.</param>
/// <param name="References">Simple names of all referenced assemblies.</param>
internal sealed record AssemblyFacts(
    string Name,
    string Path,
    bool IsContract,
    string? PluginId,
    bool HasPluginEntry,
    IReadOnlyList<string> References);
