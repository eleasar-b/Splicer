namespace EByte.Splicer.Diagnostics;

/// <summary>One reference chain that keeps an unloaded plug-in in memory.</summary>
/// <param name="Kind">The kind of reference.</param>
/// <param name="Description">A human-readable explanation with a hint how to fix it.</param>
/// <param name="Path">The chain of fields from the root to the plug-in object.</param>
public sealed record LeakCause(LeakKind Kind, string Description, string Path);
