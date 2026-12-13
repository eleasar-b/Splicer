namespace EByte.Splicer.Diagnostics;

/// <summary>A starting point of the leak search: an object that is certainly alive.</summary>
/// <param name="Description">Where the object comes from, e.g. <c>static field Foo.Bar</c>.</param>
/// <param name="Kind">What a reference found from this root means.</param>
/// <param name="Value">The object.</param>
/// <param name="HolderType">The type that declares the field holding the object, if any.</param>
/// <param name="FieldName">The name of that field, if any.</param>
/// <param name="PluginKey">The key of the live plug-in the root belongs to, if any.</param>
internal sealed record GraphRoot(
    string Description,
    LeakKind Kind,
    object? Value,
    Type? HolderType = null,
    string? FieldName = null,
    string? PluginKey = null);
