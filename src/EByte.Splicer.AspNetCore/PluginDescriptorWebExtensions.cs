namespace EByte.Splicer.AspNetCore;

/// <summary>
/// The web frontend of plug-ins, from their <c>[assembly: SplicerWebPlugin]</c>. An application shell
/// builds URLs such as <c>/apps/{key.ToLowerInvariant()}/{FrontendEntry}</c> from it.
/// </summary>
public static class PluginDescriptorWebExtensions
{
    // Characters that would be decoded or cut off when the path becomes part of a URL
    private static readonly char[] _urlSpecial = ['%', '?', '#', ':'];

    /// <summary>The web frontend of a plug-in.</summary>
    /// <param name="pluginDescriptor">The plug-in.</param>
    extension(PluginDescriptor pluginDescriptor)
    {
        /// <summary>
        /// Gets the path of the plug-in's frontend entry module relative to its <c>wwwroot</c> folder, with
        /// <c>/</c> as separator; null if it has none or the path is invalid (a warning is logged then).
        /// </summary>
        public string? FrontendEntry => WebPath(RawValue(pluginDescriptor, nameof(SplicerWebPluginAttribute.FrontendEntry)));

        /// <summary>
        /// Gets the path of the plug-in's icon relative to its <c>wwwroot</c> folder, with <c>/</c> as
        /// separator; null if it has none or the path is invalid (a warning is logged then).
        /// </summary>
        public string? Icon => WebPath(RawValue(pluginDescriptor, nameof(SplicerWebPluginAttribute.Icon)));
    }

    /// <summary>Gets a property of the plug-in's <see cref="SplicerWebPluginAttribute"/> as written.</summary>
    /// <param name="pluginDescriptor">The plug-in.</param>
    /// <param name="name">The property name.</param>
    /// <returns>The value, or null if not set.</returns>
    internal static string? RawValue(PluginDescriptor pluginDescriptor, string name)
    {
        return pluginDescriptor.AssemblyAttributes.FirstOrDefault(a => a.TypeName == typeof(SplicerWebPluginAttribute).FullName)
            ?.NamedArguments.GetValueOrDefault(name) as string;
    }

    /// <summary>Checks that a path stays inside <c>wwwroot</c> and normalizes it to forward slashes.</summary>
    /// <param name="path">The path as written.</param>
    /// <returns>The normalized path, or null if it is null or invalid.</returns>
    internal static string? WebPath(string? path)
    {
        var normalized = path?.Replace('\\', '/');
        return normalized is null
            || normalized.Length == 0
            || normalized.StartsWith('/')
            || Path.IsPathRooted(path)
            || normalized.IndexOfAny(_urlSpecial) >= 0
            || normalized.Split('/').Any(s => s is "" or "." or "..")
            ? null
            : normalized;
    }
}
