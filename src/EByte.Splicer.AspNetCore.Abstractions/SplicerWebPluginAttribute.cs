namespace EByte.Splicer.AspNetCore;

/// <summary>
/// Describes a plug-in's web frontend: the files in its <c>wwwroot</c> folder that an application
/// shell uses. Optional, on the main assembly next to <c>[assembly: SplicerPlugin]</c>.
/// </summary>
/// <remarks>
/// The ASP.NET Core integration reads this attribute from the assembly's metadata, without loading
/// it, and offers the values as <c>PluginDescriptor.FrontendEntry</c> and <c>PluginDescriptor.Icon</c>.
/// Paths are relative to <c>wwwroot</c>, use <c>/</c> or <c>\</c> as separator, and must not leave
/// <c>wwwroot</c> or contain <c>%</c>, <c>?</c>, <c>#</c> or <c>:</c>.
/// </remarks>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class SplicerWebPluginAttribute : Attribute
{
    /// <summary>
    /// Gets or sets the path of the plug-in's frontend entry module, relative to its <c>wwwroot</c>
    /// folder, such as <c>index.js</c>. An application shell loads it with <c>import()</c>.
    /// </summary>
    public string? FrontendEntry { get; set; }

    /// <summary>Gets or sets the path of the plug-in's icon, relative to its <c>wwwroot</c> folder, such as <c>icon.svg</c>.</summary>
    public string? Icon { get; set; }
}
