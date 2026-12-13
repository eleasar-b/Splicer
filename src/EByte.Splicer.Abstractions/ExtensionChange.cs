namespace EByte.Splicer;

/// <summary>What happened to the implementers of an extension point.</summary>
public enum ExtensionChange
{
    /// <summary>A plug-in with implementations has been loaded.</summary>
    Added,

    /// <summary>A plug-in with implementations is about to be unloaded.</summary>
    Removed,
}
