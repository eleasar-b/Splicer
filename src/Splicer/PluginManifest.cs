using System.Text.Json;
using System.Text.Json.Serialization;

namespace Splicer;

/// <summary>Inhalt der Datei <c>plugin.json</c> im Ordner eines Plug-ins.</summary>
public sealed record PluginManifest
{
    public const string FileName = "plugin.json";

    /// <summary>Eindeutige Id des Plug-ins.</summary>
    public required string Id { get; init; }

    /// <summary>Dateiname der Haupt-Assembly, relativ zum Plug-in-Ordner.</summary>
    public required string Assembly { get; init; }

    /// <summary>Ids der Plug-ins, deren Services dieses Plug-in nutzt.</summary>
    public IReadOnlyList<string> DependsOn { get; init; } = [];

    /// <summary>
    /// Namen der Assemblies, die dieses Plug-in für abhängige Plug-ins freigibt (typischerweise
    /// Contract-Assemblies mit Interfaces). Abhängige Plug-ins laden diese Assemblies nicht selbst,
    /// sondern bekommen genau die Instanz aus dem Ladekontext dieses Plug-ins, damit die Typen identisch sind.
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
            throw new PluginException($"Kein {FileName} in '{dir}' gefunden.");

        var manifest = JsonSerializer.Deserialize<PluginManifest>(File.ReadAllText(path), s_options)
            ?? throw new PluginException($"'{path}' ist leer.");

        if (string.IsNullOrWhiteSpace(manifest.Id) || string.IsNullOrWhiteSpace(manifest.Assembly))
            throw new PluginException($"'{path}' braucht 'id' und 'assembly'.");

        return manifest with { Directory = dir };
    }
}
