namespace EByte.Splicer;

/// <summary>
/// Marks a contract assembly: an assembly with interfaces that a plug-in shares with other plug-ins.
/// The plug-in whose folder contains the contract assembly exports it. Every plug-in that references
/// it automatically depends on that plug-in and gets the exact same assembly, so types are identical.
/// </summary>
/// <remarks>
/// Splicer matches this attribute by name (<c>EByte.Splicer.SplicerContractAttribute</c>), so a contract
/// assembly may declare its own internal copy instead of referencing EByte.Splicer.Abstractions.
/// </remarks>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class SplicerContractAttribute : Attribute;
