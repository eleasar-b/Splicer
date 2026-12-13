namespace EByte.Splicer.Diagnostics;

/// <summary>An object reached during the leak search.</summary>
/// <param name="Value">The object.</param>
/// <param name="Parent">The index of the node it was reached from, or -1 for the root.</param>
/// <param name="Edge">How it was reached from the parent, e.g. <c>._items</c> or <c>[3]</c>.</param>
/// <param name="HolderType">The type that declares the field holding the object, if any.</param>
/// <param name="FieldName">The name of that field, if any.</param>
internal readonly record struct GraphNode(object Value, int Parent, string Edge, Type? HolderType, string? FieldName);
