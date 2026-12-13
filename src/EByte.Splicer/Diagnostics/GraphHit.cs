namespace EByte.Splicer.Diagnostics;

/// <summary>A reference chain from a root to an object of the unloaded plug-in. Holds only text.</summary>
/// <param name="Root">The root's description.</param>
/// <param name="Kind">The root's kind.</param>
/// <param name="PluginKey">The live plug-in the root belongs to, if any.</param>
/// <param name="Path">The chain of fields from the root to the plug-in object.</param>
/// <param name="Target">What was found, e.g. a type name or a delegate handler.</param>
/// <param name="EventName">The event that holds the handler, if the chain ends in an event.</param>
/// <param name="ViaTimer">True if the chain passes through a timer.</param>
internal sealed record GraphHit(
    string Root,
    LeakKind Kind,
    string? PluginKey,
    string Path,
    string Target,
    string? EventName,
    bool ViaTimer);
