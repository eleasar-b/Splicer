using System.Runtime.CompilerServices;
using EByte.Splicer.Services;
using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer.Loading;

/// <summary>The host's bookkeeping for one loaded plug-in. Dropped completely on unload.</summary>
/// <param name="Descriptor">What the plug-in folder contains.</param>
/// <param name="Dependencies">The plug-ins whose contracts this plug-in uses.</param>
/// <param name="Context">The plug-in's collectible load context.</param>
/// <param name="Instance">The plug-in's entry point.</param>
/// <param name="Services">The plug-in's own service provider.</param>
/// <param name="OwnDescriptors">The registrations the plug-in made itself.</param>
/// <param name="AllDescriptors">All registrations of the plug-in's container, forwarders included, in order.</param>
internal sealed record LoadedPlugin(
    PluginDescriptor Descriptor,
    IReadOnlyList<LoadedPlugin> Dependencies,
    PluginLoadContext Context,
    IPlugin Instance,
    ServiceProvider Services,
    IReadOnlyList<ServiceDescriptor> OwnDescriptors,
    IReadOnlyList<ServiceDescriptor> AllDescriptors)
{
    private readonly HashSet<Type> _ownServiceTypes = OwnDescriptors.Select(d => d.ServiceType).ToHashSet();

    /// <summary>Gets the plug-in's key.</summary>
    public string Key => Descriptor.Key;

    /// <summary>
    /// Checks whether the plug-in registered a service type itself, directly or as an open generic
    /// such as <c>IHandler&lt;&gt;</c> for <c>IHandler&lt;Foo&gt;</c>.
    /// </summary>
    /// <param name="serviceType">A closed service type.</param>
    /// <returns>True if the plug-in may provide implementations of it.</returns>
    public bool Registers(Type serviceType)
    {
        return _ownServiceTypes.Contains(serviceType)
               || (serviceType.IsConstructedGenericType && _ownServiceTypes.Contains(serviceType.GetGenericTypeDefinition()));
    }

    /// <summary>
    /// Resolves only the implementations the plug-in registered itself, not the forwarded ones of its
    /// dependencies. They are resolved in a scope that is dropped again, so repeated calls do not pile
    /// up forwarded transients in the plug-in's root provider. The scope is not disposed: the caller
    /// uses the instances afterwards, and transients it does not dispose are left to the garbage collector.
    /// </summary>
    /// <param name="serviceType">A closed service type.</param>
    /// <returns>The implementations, or none if the plug-in is being stopped right now.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public IEnumerable<object> ResolveOwn(Type serviceType)
    {
        var own = new HashSet<ServiceDescriptor>(OwnDescriptors, ReferenceEqualityComparer.Instance);
        var matching = ServicePositions.Matching(AllDescriptors, serviceType);
        if (!matching.Any(own.Contains))
        {
            return [];
        }

        List<object?> all;
        try
        {
            all = ServicePositions.Resolve(Services.CreateScope().ServiceProvider, serviceType, matching) ?? [];
        }
        catch (ObjectDisposedException ex) when (ex.ObjectName == nameof(IServiceProvider))
        {
            // Resolved without the host's lock: the plug-in was stopped meanwhile. Microsoft's container
            // names itself IServiceProvider (a test checks this); the plug-in's own disposed objects still throw.
            return [];
        }

        return matching
            .Select((descriptor, index) => own.Contains(descriptor) && index < all.Count ? all[index] : null)
            .OfType<object>()
            .ToList();
    }
}
