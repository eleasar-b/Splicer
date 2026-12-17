namespace EByte.Splicer;

/// <summary>A service that a plug-in's classes take in their constructors, read without loading the plug-in.</summary>
/// <param name="Type">The service type; for <see cref="ServiceDependencyKind.Many"/> the element type.</param>
/// <param name="Kind">How the constructors ask for it. If several do, the strictest wins: required, then optional, then many.</param>
public sealed record ServiceDependency(TypeIdentity Type, ServiceDependencyKind Kind);
