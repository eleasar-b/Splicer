namespace Splicer;

/// <summary>The arguments of an assembly's <see cref="SplicerPluginAttribute"/>, read from its metadata.</summary>
/// <param name="Id">The id, as written.</param>
/// <param name="Key">The programming key.</param>
internal sealed record PluginAttributeData(string? Id, string? Key)
{
    /// <summary>Gets the display name, if set.</summary>
    public string? DisplayName { get; init; }

    /// <summary>Gets the version, if set.</summary>
    public string? Version { get; init; }

    /// <summary>Gets the icon path relative to <c>wwwroot</c>, if set.</summary>
    public string? Icon { get; init; }

    /// <summary>Gets the frontend entry module path relative to <c>wwwroot</c>, if set.</summary>
    public string? FrontendEntry { get; init; }
}
