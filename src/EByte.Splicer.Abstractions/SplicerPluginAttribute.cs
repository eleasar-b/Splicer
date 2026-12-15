namespace EByte.Splicer;

/// <summary>
/// Identifies a plug-in. Required on the main assembly of every plug-in (the assembly with the
/// <see cref="IPlugin"/> implementation); contract packages do not need it.
/// </summary>
/// <remarks>
/// The <see cref="Id"/> is the plug-in's identity and must never change: hosts attach persisted
/// data, permissions and licenses to it. The <see cref="Key"/> is the plug-in's address and namespace:
/// the host uses it to unload or reload the plug-in, and host integrations may use it to address
/// the plug-in's resources. A plug-in may change its key in a new version; a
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

    /// <summary>
    /// Gets or sets a short description of the plug-in for users. Defaults to the main assembly's
    /// description (<c>&lt;Description&gt;</c> in the project file).
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the plug-in's authors, several separated by commas as in NuGet. Defaults to the
    /// main assembly's company (<c>&lt;Authors&gt;</c> or <c>&lt;Company&gt;</c> in the project file).
    /// </summary>
    public string? Authors { get; set; }
}
