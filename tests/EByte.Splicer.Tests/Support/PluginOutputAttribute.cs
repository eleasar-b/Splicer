namespace EByte.Splicer.Tests.Support;

/// <summary>Tells the tests where the build put the sample plug-ins.</summary>
/// <param name="path">The plug-in output folder.</param>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class PluginOutputAttribute(string path) : Attribute
{
    /// <summary>Gets the plug-in output folder.</summary>
    public string Path { get; } = path;
}
