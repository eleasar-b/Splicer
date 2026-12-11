using System.Text.Json;
using System.Text.Json.Serialization;

namespace Splicer;

/// <summary>Contents of the <c>plugin.json</c> file in a plug-in's folder.</summary>
public sealed record PluginManifest
{
    public const string FileName = "plugin.json";

    /// <summary>Unique id of the plug-in.</summary>
    public required string Id { get; init; }

    /// <summary>File name of the main assembly, relative to the plug-in folder.</summary>
    public required string Assembly { get; init; }

    /// <summary>Ids of the plug-ins whose services this plug-in uses.</summary>
    public IReadOnlyList<string> DependsOn { get; init; } = [];

    /// <summary>
    /// Names of the assemblies this plug-in shares with dependent plug-ins (typically contract
    /// assemblies with interfaces). Dependent plug-ins do not load these assemblies themselves;
    /// they get the exact instance from this plug-in's load context, so the types are identical.
    /// </summary>
    public IReadOnlyList<string> Exports { get; init; } = [];

    [JsonIgnore]
    public string Directory { get; init; } = "";

    private static readonly JsonSerializerOptions s_options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static PluginManifest Read(string pluginDirectory)
    {
        var dir = Path.GetFullPath(pluginDirectory);
        var path = Path.Combine(dir, FileName);
        if (!File.Exists(path))
            throw new PluginException($"No {FileName} found in '{dir}'.");

        var manifest = JsonSerializer.Deserialize<PluginManifest>(File.ReadAllText(path), s_options)
            ?? throw new PluginException($"'{path}' is empty.");

        if (string.IsNullOrWhiteSpace(manifest.Id) || string.IsNullOrWhiteSpace(manifest.Assembly))
            throw new PluginException($"'{path}' requires 'id' and 'assembly'.");

        return manifest with { Directory = dir };
    }
}
