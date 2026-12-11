using Microsoft.Extensions.DependencyInjection;

namespace Splicer;

/// <summary>The host's bookkeeping for one loaded plug-in. Dropped completely on unload.</summary>
/// <param name="Descriptor">What the plug-in folder contains.</param>
/// <param name="Dependencies">The plug-ins whose contracts this plug-in uses.</param>
/// <param name="Context">The plug-in's collectible load context.</param>
/// <param name="Instance">The plug-in's entry point.</param>
/// <param name="Services">The plug-in's own service provider.</param>
/// <param name="OwnDescriptors">The registrations the plug-in made itself.</param>
internal sealed record LoadedPlugin(
    PluginDescriptor Descriptor,
    IReadOnlyList<LoadedPlugin> Dependencies,
    PluginLoadContext Context,
    IPlugin Instance,
    ServiceProvider Services,
    IReadOnlyList<ServiceDescriptor> OwnDescriptors)
{
    /// <summary>Gets the service types the plug-in registered itself.</summary>
    public IReadOnlySet<Type> OwnServiceTypes { get; } = OwnDescriptors.Select(d => d.ServiceType).ToHashSet();

    /// <summary>Gets the plug-in's id.</summary>
    public string Id => Descriptor.Id;
}
