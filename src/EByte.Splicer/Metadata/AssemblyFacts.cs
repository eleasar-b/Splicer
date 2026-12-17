namespace EByte.Splicer.Metadata;

/// <summary>What Splicer knows about one assembly file, read from its metadata.</summary>
/// <param name="Identity">The assembly's name and version.</param>
/// <param name="Path">Full path of the file.</param>
/// <param name="IsContract">True if the assembly has <see cref="SplicerContractAttribute"/>.</param>
/// <param name="Plugin">The arguments of <see cref="SplicerPluginAttribute"/>, if present.</param>
/// <param name="HasPluginEntry">True if the assembly has a public <see cref="IPlugin"/> class.</param>
/// <param name="References">All referenced assemblies with the versions they were compiled against.</param>
internal sealed record AssemblyFacts(
    AssemblyIdentity Identity,
    string Path,
    bool IsContract,
    PluginAttributeData? Plugin,
    bool HasPluginEntry,
    IReadOnlyList<AssemblyIdentity> References)
{
    /// <summary>Gets the assembly's simple name.</summary>
    public string Name => Identity.Name;

    /// <summary>Gets the value of the assembly's <c>AssemblyInformationalVersionAttribute</c>, if present.</summary>
    public string? InformationalVersion { get; init; }

    /// <summary>Gets the assembly's attributes, read from its metadata.</summary>
    public IReadOnlyList<AssemblyAttributeData> Attributes { get; init; } = [];

    /// <summary>Gets the full names of the classes that implement <see cref="IPlugin"/>, abstract ones included.</summary>
    public IReadOnlySet<string> PluginBaseTypes { get; init; } = new HashSet<string>();

    /// <summary>
    /// Gets the base classes from other assemblies of public, non-abstract classes that do not implement
    /// <see cref="IPlugin"/> on their own, as (assembly name, full type name).
    /// </summary>
    public IReadOnlyList<(string Assembly, string Type)> ExternalBases { get; init; } = [];

    /// <summary>Gets the public interfaces of a contract assembly with their attributes; empty for other assemblies.</summary>
    public IReadOnlyList<ContractTypeData> ContractTypes { get; init; } = [];

    /// <summary>Gets the interfaces the classes implement; read only for a plug-in's main assembly.</summary>
    public IReadOnlyList<TypeIdentity> ImplementedInterfaces { get; init; } = [];

    /// <summary>Gets the services the classes' constructors take; read only for a plug-in's main assembly.</summary>
    public IReadOnlyList<ServiceDependency> ServiceDependencies { get; init; } = [];
}
