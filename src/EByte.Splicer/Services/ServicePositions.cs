using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer.Services;

/// <summary>
/// Maps registrations to the instances <see cref="ServiceProviderServiceExtensions.GetServices"/>
/// returns. For a closed generic type such as <c>IFoo&lt;int&gt;</c>, Microsoft DI also returns the
/// instances of an open <c>IFoo&lt;&gt;</c> registration, in registration order, so positions are
/// counted over all matching registrations, not only the closed ones. An open registration whose
/// implementation's constraints do not fit the type arguments is skipped, as Microsoft DI does.
/// </summary>
internal static class ServicePositions
{
    /// <summary>Returns the non-keyed registrations that contribute to <c>GetServices(serviceType)</c>, in order.</summary>
    /// <param name="descriptors">All registrations of a container.</param>
    /// <param name="serviceType">A closed service type.</param>
    /// <returns>The matching registrations.</returns>
    public static List<ServiceDescriptor> Matching(IEnumerable<ServiceDescriptor> descriptors, Type serviceType)
    {
        var definitionType = serviceType.IsConstructedGenericType ? serviceType.GetGenericTypeDefinition() : null;
        return descriptors
            .Where(d => !d.IsKeyedService
                        && (d.ServiceType == serviceType || (d.ServiceType == definitionType && Fits(d, serviceType.GenericTypeArguments))))
            .ToList();
    }

    /// <summary>Checks whether an open generic registration can be closed over the type arguments.</summary>
    private static bool Fits(ServiceDescriptor openGenericServiceDescriptor, Type[] arguments)
    {
        try
        {
            openGenericServiceDescriptor.ImplementationType?.MakeGenericType(arguments);
            return true;
        }
        catch (ArgumentException)
        {
            return false; // a constraint is violated
        }
    }

    /// <summary>Resolves all instances of a type, one per matching registration.</summary>
    /// <param name="serviceProvider">The container or scope to resolve from.</param>
    /// <param name="serviceType">A closed service type.</param>
    /// <param name="matching">The result of <see cref="Matching"/> for the container.</param>
    /// <returns>
    /// The instances in the order of <paramref name="matching"/>, or null if their number differs (for
    /// example because an open generic's constraints do not fit), so positions cannot be trusted.
    /// </returns>
    public static List<object?>? Resolve(IServiceProvider serviceProvider, Type serviceType, List<ServiceDescriptor> matching)
    {
        var all = serviceProvider.GetServices(serviceType).ToList();
        return all.Count == matching.Count ? all : null;
    }
}
