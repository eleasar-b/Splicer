namespace Splicer;

/// <summary>
/// Identifies a plug-in. Required on the main assembly of every plug-in (the assembly with the
/// <see cref="IPlugin"/> implementation); contract packages do not need it.
/// </summary>
/// <remarks>
/// The <see cref="Id"/> is the plug-in's identity and must never change: hosts attach persisted
/// data, permissions and licenses to it. The <see cref="Key"/> is the plug-in's address and namespace:
/// the host uses it to unload or reload the plug-in, and the ASP.NET Core integration prefixes the
/// plug-in's routes and static files with it. A plug-in may change its key in a new version; a
/// different plug-in that reuses a known key is recognized by its different id.
/// </remarks>
/// <param name="id">The plug-in's id: a GUID in any format <see cref="Guid.Parse(string)"/> accepts, not all zeros.</param>
/// <param name="key">
/// The plug-in's programming key, such as <c>EByte.Postgres</c>: one or more segments separated by
/// dots, each starting with an ASCII letter followed by ASCII letters or digits, at most 64
/// characters in all. Keys are compared case-insensitively.
/// </param>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class SplicerPluginAttribute(string id, string key) : Attribute
{
    /// <summary>Gets the plug-in's id, a GUID that never changes.</summary>
    public string Id { get; } = id;

    /// <summary>Gets the plug-in's programming key, its address and namespace.</summary>
    public string Key { get; } = key;

    /// <summary>Gets or sets the name shown to users. Defaults to the key.</summary>
    public string? DisplayName { get; set; }

    /// <summary>
    /// Gets or sets the plug-in's version. Defaults to the main assembly's informational version
    /// (<c>&lt;Version&gt;</c> in the project file), or else its assembly version.
    /// </summary>
    public string? Version { get; set; }

    /// <summary>Gets or sets the path of the plug-in's icon, relative to its <c>wwwroot</c> folder, such as <c>icon.svg</c>.</summary>
    public string? Icon { get; set; }

    /// <summary>
    /// Gets or sets the path of the plug-in's frontend entry module, relative to its <c>wwwroot</c>
    /// folder, such as <c>index.js</c>. An application shell loads it with <c>import()</c>.
    /// </summary>
    public string? FrontendEntry { get; set; }
}
