namespace EByte.Splicer.Metadata;

/// <summary>Reads and checks a plug-in's identity from its main assembly's <see cref="SplicerPluginAttribute"/>.</summary>
internal static class PluginIdentityReader
{
    /// <summary>Reads and checks the main assembly's <see cref="SplicerPluginAttribute"/>.</summary>
    /// <param name="main">The main assembly.</param>
    /// <returns>A descriptor with the identity and metadata set.</returns>
    /// <exception cref="PluginException">The attribute is missing or invalid.</exception>
    public static PluginDescriptor Read(AssemblyFacts main)
    {
        if (main.Plugin is not { } attribute)
        {
            throw new PluginException(
                $"'{main.Path}' has no [assembly: SplicerPlugin] attribute. Every plug-in needs one, for example " +
                $"[assembly: SplicerPlugin(\"{Guid.NewGuid()}\", \"{main.Name}\")] with a new GUID that never changes.");
        }

        if (attribute.Key is null)
        {
            throw new PluginException(
                $"'{main.Path}' uses [assembly: SplicerPlugin(\"{attribute.Id}\")] from Splicer 0.1. Since 0.2 the attribute " +
                $"takes an id and a key, for example [assembly: SplicerPlugin(\"{Guid.NewGuid()}\", \"{main.Name}\")] with a " +
                "new GUID that never changes; the old id becomes the key.");
        }

        if (!Guid.TryParse(attribute.Id, out var id) || id == Guid.Empty)
        {
            throw new PluginException($"'{main.Path}': the plug-in id '{attribute.Id}' is not a GUID, or it is all zeros.");
        }

        if (!PluginKeyFormat.IsValid(attribute.Key))
        {
            throw new PluginException(
                $"'{main.Path}': the plug-in key '{attribute.Key}' is invalid. A key is one or more segments separated by dots, " +
                $"each an ASCII letter followed by ASCII letters or digits, at most {PluginKeyFormat.MaxLength} characters, such as 'EByte.Postgres'.");
        }

        return new PluginDescriptor
        {
            Id = id,
            Key = attribute.Key,
            DisplayName = string.IsNullOrWhiteSpace(attribute.DisplayName) ? attribute.Key : attribute.DisplayName,
            Version = attribute.Version ?? WithoutBuildMetadata(main.InformationalVersion) ?? main.Identity.Version.ToString(),
            AssemblyAttributes = main.Attributes,
        };
    }

    /// <summary>Drops the build metadata (<c>+&lt;commit&gt;</c>) that the SDK appends to the informational version.</summary>
    private static string? WithoutBuildMetadata(string? version)
        => version?.IndexOf('+', StringComparison.Ordinal) is > 0 and var plus ? version[..plus] : version;

}
