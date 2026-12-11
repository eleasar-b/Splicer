namespace Splicer;

/// <summary>What Splicer knows about one assembly file, read from its metadata.</summary>
/// <param name="Identity">The assembly's name and version.</param>
/// <param name="Path">Full path of the file.</param>
/// <param name="IsContract">True if the assembly has <see cref="SplicerContractAttribute"/>.</param>
/// <param name="PluginId">The id from <see cref="SplicerPluginAttribute"/>, if present.</param>
/// <param name="HasPluginEntry">True if the assembly has a public <see cref="IPlugin"/> class.</param>
/// <param name="References">All referenced assemblies with the versions they were compiled against.</param>
internal sealed record AssemblyFacts(
    AssemblyIdentity Identity,
    string Path,
    bool IsContract,
    string? PluginId,
    bool HasPluginEntry,
    IReadOnlyList<AssemblyIdentity> References)
{
    /// <summary>Gets the assembly's simple name.</summary>
    public string Name => Identity.Name;
}
