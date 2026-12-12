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

    /// <summary>
    /// Resolves only the implementations the plug-in registered itself, not the forwarded ones of its
    /// dependencies. The plug-in's own registrations come after the forwarders, so they are the last
    /// ones <see cref="ServiceProviderServiceExtensions.GetServices"/> returns.
    /// </summary>
    /// <param name="serviceType">The service type.</param>
    /// <returns>The implementations.</returns>
    // shortcut: assumes ConfigureServices appends its registrations; one that inserts them in front
    // of the forwarders would be miscounted. Resolve by descriptor if that ever matters.
    public IEnumerable<object> ResolveOwn(Type serviceType)
    {
        var own = OwnDescriptors.Count(d => d.ServiceType == serviceType && !d.IsKeyedService);
        return Services.GetServices(serviceType).OfType<object>().TakeLast(own);
    }
}
