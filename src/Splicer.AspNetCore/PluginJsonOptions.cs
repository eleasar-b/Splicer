using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Splicer.AspNetCore;

/// <summary>
/// Creates a plug-in's own copy of the host's Minimal API JSON options.
/// </summary>
/// <remarks>
/// <see cref="JsonSerializerOptions"/> caches the metadata of every type it has serialized. If a
/// plug-in's types (its request and response types) went through the host's options, that cache
/// would keep the plug-in in memory after it was unloaded. With a copy per plug-in, the cache is
/// dropped together with the plug-in's endpoints.
/// </remarks>
internal static class PluginJsonOptions
{
    private static readonly PropertyInfo[] s_settings = typeof(JsonSerializerOptions)
        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p is { CanRead: true, CanWrite: true } && p.GetIndexParameters().Length == 0
                    && p.GetCustomAttribute<ObsoleteAttribute>() is null
                    && p.Name != nameof(JsonSerializerOptions.TypeInfoResolver))
        .ToArray();

    /// <summary>Copies the host's JSON options.</summary>
    /// <param name="hostServices">The application's service provider.</param>
    /// <returns>The plug-in's options, with the host's settings, converters and resolvers.</returns>
    public static IOptions<JsonOptions> Create(IServiceProvider hostServices)
    {
        var source = hostServices.GetService<IOptions<JsonOptions>>()?.Value.SerializerOptions;
        var copy = new JsonOptions();
        if (source is null)
        {
            return Options.Create(copy);
        }

        var target = copy.SerializerOptions;
        foreach (var setting in s_settings)
        {
            var value = setting.GetValue(source);
            if (!Equals(value, setting.GetValue(target)))
            {
                setting.SetValue(target, value);
            }
        }

        foreach (var converter in source.Converters)
        {
            target.Converters.Add(converter);
        }

        // A new resolver instance: options with equal settings and the same resolver instance share
        // one metadata cache, which would bring back the host's cache.
        target.TypeInfoResolver = source.TypeInfoResolver?.WithAddedModifier(static _ => { });
        return Options.Create(copy);
    }
}
