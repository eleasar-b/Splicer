namespace EByte.Splicer;

/// <summary>
/// A public interface of a contract assembly with its attributes, read from metadata without loading
/// the assembly. Hosts use it to find interfaces they mark with their own attributes, such as service
/// roles, in contracts that plug-ins bring.
/// </summary>
/// <param name="Type">The interface.</param>
/// <param name="Attributes">The interface's attributes, as plain data like <see cref="AssemblyAttributeData"/>.</param>
public sealed record ContractTypeData(TypeIdentity Type, IReadOnlyList<AssemblyAttributeData> Attributes);
