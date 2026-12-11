namespace Splicer;

/// <summary>
/// Marks a contract assembly: an assembly with interfaces that a plug-in shares with other plug-ins.
/// The plug-in whose folder contains the contract assembly exports it. Every plug-in that references
/// it automatically depends on that plug-in and gets the exact same assembly, so types are identical.
/// </summary>
/// <remarks>
/// Splicer matches this attribute by name (<c>Splicer.SplicerContractAttribute</c>), so a contract
/// assembly may declare its own internal copy instead of referencing Splicer.Abstractions.
/// </remarks>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class SplicerContractAttribute : Attribute;

/// <summary>
/// Optional. Overrides the plug-in id, which by default is the name of the plug-in's main assembly.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class SplicerPluginAttribute(string id) : Attribute
{
    public string Id { get; } = id;
}
