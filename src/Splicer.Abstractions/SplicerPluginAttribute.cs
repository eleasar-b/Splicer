namespace Splicer;

/// <summary>
/// Optional. Overrides the plug-in id, which by default is the name of the plug-in's main assembly.
/// </summary>
/// <param name="id">The plug-in id to use.</param>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class SplicerPluginAttribute(string id) : Attribute
{
    /// <summary>Gets the plug-in id.</summary>
    public string Id { get; } = id;
}
