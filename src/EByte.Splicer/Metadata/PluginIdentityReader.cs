namespace EByte.Splicer.Metadata;

/// <summary>Reads and checks a plug-in's identity from its main assembly's <see cref="SplicerPluginAttribute"/>.</summary>
internal static class PluginIdentityReader
{
    /// <summary>Reads and checks the main assembly's <see cref="SplicerPluginAttribute"/>.</summary>
    /// <param name="mainAssemblyFacts">The main assembly.</param>
    /// <returns>A descriptor with the identity and metadata set.</returns>
    /// <exception cref="PluginException">The attribute is missing or invalid.</exception>
    public static PluginDescriptor Read(AssemblyFacts mainAssemblyFacts)
    {
        if (mainAssemblyFacts.Plugin is not { } pluginAttributeData)
        {
            throw new PluginException(
                $"'{mainAssemblyFacts.Path}' has no [assembly: SplicerPlugin] attribute. Every plug-in needs one, for example " +
                $"[assembly: SplicerPlugin(\"{Guid.NewGuid()}\", \"{mainAssemblyFacts.Name}\")] with a new GUID that never changes.");
        }

        if (pluginAttributeData.Key is null)
        {
            throw new PluginException(
                $"'{mainAssemblyFacts.Path}' uses [assembly: SplicerPlugin(\"{pluginAttributeData.Id}\")] from Splicer 0.1. Since 0.2 the attribute " +
                $"takes an id and a key, for example [assembly: SplicerPlugin(\"{Guid.NewGuid()}\", \"{mainAssemblyFacts.Name}\")] with a " +
                "new GUID that never changes; the old id becomes the key.");
        }

        if (!Guid.TryParse(pluginAttributeData.Id, out var id) || id == Guid.Empty)
        {
            throw new PluginException($"'{mainAssemblyFacts.Path}': the plug-in id '{pluginAttributeData.Id}' is not a GUID, or it is all zeros.");
        }

        if (!PluginKeyFormat.IsValid(pluginAttributeData.Key))
        {
            throw new PluginException(
                $"'{mainAssemblyFacts.Path}': the plug-in key '{pluginAttributeData.Key}' is invalid. A key is one or more segments separated by dots, " +
                $"each an ASCII letter followed by ASCII letters or digits, at most {PluginKeyFormat.MaxLength} characters, such as 'EByte.Postgres'.");
        }

        return new PluginDescriptor
        {
            Id = id,
            Key = pluginAttributeData.Key,
            DisplayName = string.IsNullOrWhiteSpace(pluginAttributeData.DisplayName) ? pluginAttributeData.Key : pluginAttributeData.DisplayName,
            Version = pluginAttributeData.Version ?? WithoutBuildMetadata(mainAssemblyFacts.InformationalVersion) ?? mainAssemblyFacts.Identity.Version.ToString(),
            Description = TextOrNull(pluginAttributeData.Description) ?? TextOrNull(FirstArgument(mainAssemblyFacts, "System.Reflection.AssemblyDescriptionAttribute")),
            Authors = TextOrNull(pluginAttributeData.Authors) ?? CompanyAsAuthors(mainAssemblyFacts),
            AssemblyAttributes = mainAssemblyFacts.Attributes,
        };
    }

    /// <summary>
    /// The main assembly's company, unless it is the assembly name: the .NET SDK sets <c>Company</c> to
    /// <c>Authors</c>, which defaults to the assembly name when the project sets neither.
    /// </summary>
    private static string? CompanyAsAuthors(AssemblyFacts mainAssemblyFacts)
    {
        var company = TextOrNull(FirstArgument(mainAssemblyFacts, "System.Reflection.AssemblyCompanyAttribute"));
        return string.Equals(company, mainAssemblyFacts.Name, StringComparison.Ordinal) ? null : company;
    }

    private static string? FirstArgument(AssemblyFacts assemblyFacts, string attributeTypeName)
    {
        return assemblyFacts.Attributes.FirstOrDefault(a => a.TypeName == attributeTypeName)?.Arguments is [string text, ..] ? text : null;
    }

    private static string? TextOrNull(string? text)
    {
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    /// <summary>Drops the build metadata (<c>+&lt;commit&gt;</c>) that the SDK appends to the informational version.</summary>
    private static string? WithoutBuildMetadata(string? version)
    {
        return version?.IndexOf('+', StringComparison.Ordinal) is > 0 and var plus ? version[..plus] : version;
    }
}
