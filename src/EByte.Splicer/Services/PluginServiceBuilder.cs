using System.Diagnostics;
using EByte.Splicer.Extensions;
using EByte.Splicer.Lifecycle;
using EByte.Splicer.Loading;
using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer.Services;

/// <summary>
/// Builds each plug-in's own service provider and makes host services and the services of the
/// plug-in's dependencies resolvable in it.
/// </summary>
internal sealed class PluginServiceBuilder
{
    private readonly IServiceProvider? _hostProvider;
    private readonly IReadOnlyList<ServiceDescriptor> _hostDescriptors;
    private readonly IReadOnlyList<ServiceDescriptor> _allHostDescriptors;
    private readonly ExtensionRegistry _extensions;
    private readonly Dictionary<Type, List<object?>> _hostSingletons = [];

    /// <summary>Initializes a new instance.</summary>
    /// <param name="hostProvider">The host's provider, or null if the host has no services.</param>
    /// <param name="hostServices">The host's registrations, needed because a provider cannot be enumerated.</param>
    /// <param name="options">Decides which host services are exposed.</param>
    /// <param name="sharedAssemblies">Assemblies shared by host and plug-ins.</param>
    /// <param name="extensions">Provides <see cref="IExtensions{T}"/> to plug-ins.</param>
    public PluginServiceBuilder(
        IServiceProvider? hostProvider,
        IEnumerable<ServiceDescriptor>? hostServices,
        SplicerOptions options,
        IReadOnlySet<string> sharedAssemblies,
        ExtensionRegistry extensions)
    {
        _hostProvider = hostProvider;
        _extensions = extensions;
        _allHostDescriptors = hostProvider is null || hostServices is null ? [] : hostServices.ToList();
        _hostDescriptors = Exposed(_allHostDescriptors, options, sharedAssemblies);
        CreateHostSingletons();
    }

    /// <summary>Lets the plug-in register its services and builds its provider.</summary>
    /// <param name="plugin">The plug-in being loaded.</param>
    /// <param name="instance">The plug-in's entry point.</param>
    /// <param name="dependencies">The loaded plug-ins it depends on.</param>
    /// <param name="ownDescriptors">Receives the registrations the plug-in made itself.</param>
    /// <param name="allDescriptors">Receives all registrations of the plug-in's container, in order.</param>
    /// <returns>The plug-in's own service provider.</returns>
    public ServiceProvider Build(
        PluginDescriptor plugin,
        IPlugin instance,
        IReadOnlyList<LoadedPlugin> dependencies,
        out IReadOnlyList<ServiceDescriptor> ownDescriptors,
        out IReadOnlyList<ServiceDescriptor> allDescriptors)
    {
        var services = new ServiceCollection();
        AddHostServices(services);
        foreach (var dependency in Transitive(dependencies))
        {
            AddExportedServices(services, dependency);
        }

        services.AddSingleton(new PluginInfo(plugin.Id, plugin.Key, plugin.Directory)
        {
            Assembly = plugin.IsContractPackage ? null : instance.GetType().Assembly,
        });
        services.AddSingleton(_extensions);
        services.AddSingleton(typeof(IExtensions<>), typeof(ExtensionSet<>));
        services.AddTransient<ForwardedScope>();

        // By reference, not by position: ConfigureServices may also remove registrations.
        var existing = new HashSet<ServiceDescriptor>(services, ReferenceEqualityComparer.Instance);
        instance.ConfigureServices(services);
        ownDescriptors = services.Where(d => !existing.Contains(d)).ToList();
        allDescriptors = services.ToList();

        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true,
        });
    }

    /// <summary>
    /// Creates the exposed host singletons now, while the host is created, so the host's container
    /// disposes them after the host and loads do not create them again. One that fails is created
    /// again on each load that needs it.
    /// </summary>
    private void CreateHostSingletons()
    {
        var types = _hostDescriptors
            .Where(d => !d.ServiceType.IsGenericTypeDefinition && d.Lifetime == ServiceLifetime.Singleton && d.ImplementationInstance is null)
            .Select(d => d.ServiceType)
            .Distinct();
        foreach (var type in types)
        {
            try
            {
                if (SnapshotSingletons(_hostProvider!, type, ServicePositions.Matching(_allHostDescriptors, type)) is { } instances)
                {
                    _hostSingletons[type] = instances;
                }
            }
            catch (Exception ex)
            {
                Trace.TraceInformation($"Splicer: host service '{type}' is created on the first load that uses it: {ex.Message}");
            }
        }
    }

    private static IEnumerable<LoadedPlugin> Transitive(IEnumerable<LoadedPlugin> direct)
    {
        var seen = new HashSet<LoadedPlugin>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<LoadedPlugin>(direct);
        while (stack.TryPop(out var plugin))
        {
            if (!seen.Add(plugin))
            {
                continue;
            }

            yield return plugin;
            foreach (var dependency in plugin.Dependencies)
            {
                stack.Push(dependency);
            }
        }
    }

    /// <summary>
    /// Closed host services are forwarded to the host's provider. Open generics such as
    /// <c>ILogger&lt;&gt;</c> are registered again with the host's implementation type, so the plug-in's
    /// container builds them from forwarded services (e.g. <c>ILoggerFactory</c>).
    /// </summary>
    private void AddHostServices(IServiceCollection services)
    {
        if (_hostProvider is null)
        {
            return;
        }

        foreach (var openGeneric in _hostDescriptors.Where(d => d.ServiceType.IsGenericTypeDefinition))
        {
            services.Add(openGeneric);
        }

        foreach (var group in _hostDescriptors.Where(d => !d.ServiceType.IsGenericTypeDefinition).GroupBy(d => d.ServiceType))
        {
            var snapshot = _hostSingletons.GetValueOrDefault(group.Key);
            AddForwarders(services, group.Key, group.ToList(), _allHostDescriptors, _hostProvider, snapshot);
        }
    }

    /// <summary>
    /// Makes a dependency's services visible if their service type lives in an assembly the
    /// dependency exports. Calls go straight to the dependency's instances; no proxies, no RPC.
    /// </summary>
    private static void AddExportedServices(IServiceCollection services, LoadedPlugin dependency)
    {
        var exported = ForwardableGroups(dependency.OwnDescriptors)
            .Where(g => dependency.Descriptor.ExportsAssembly(g.Key.Assembly.GetName().Name!));

        foreach (var group in exported)
        {
            AddForwarders(services, group.Key, group.ToList(), dependency.AllDescriptors, dependency.Services);
        }
    }

    /// <summary>
    /// Adds one registration per source registration, so that both <c>T</c> and
    /// <c>IEnumerable&lt;T&gt;</c> resolve exactly the source's instances.
    /// </summary>
    /// <remarks>
    /// Singletons are forwarded as instances, resolved now: Microsoft DI never disposes instances it
    /// was handed, so unloading a plug-in cannot dispose a singleton that still belongs to the host or
    /// to a dependency. Transients are created from their registration for each consumer
    /// (<see cref="ForwardedScope"/>), so the source container does not keep them.
    /// </remarks>
    private static void AddForwarders(
        IServiceCollection services,
        Type serviceType,
        List<ServiceDescriptor> sources,
        IReadOnlyList<ServiceDescriptor> allSourceDescriptors,
        IServiceProvider source,
        List<object?>? singletons = null)
    {
        var matching = ServicePositions.Matching(allSourceDescriptors, serviceType);
        if (singletons is null && sources.Any(d => d.Lifetime == ServiceLifetime.Singleton && d.ImplementationInstance is null))
        {
            singletons = SnapshotSingletons(source, serviceType, matching);
            if (singletons is null)
            {
                Trace.TraceWarning($"Splicer: '{serviceType}' is not forwarded: its registrations do not match the instances the container returns.");
                return;
            }
        }

        foreach (var registration in sources)
        {
            if (registration.Lifetime == ServiceLifetime.Singleton)
            {
                services.AddSingleton(serviceType, registration.ImplementationInstance ?? singletons![matching.IndexOf(registration)]!);
            }
            else
            {
                services.AddTransient(serviceType, sp => ForwardedScope.Create(sp, source, registration));
            }
        }
    }

    /// <summary>
    /// Resolves all instances of a type to pick the singletons from. If other lifetimes are registered
    /// for the type too, this happens in a scope that is disposed again, so the source's root
    /// provider does not keep the transients created along the way, and scoped ones resolve at all.
    /// </summary>
    private static List<object?>? SnapshotSingletons(IServiceProvider source, Type serviceType, List<ServiceDescriptor> matching)
    {
        if (matching.All(d => d.Lifetime == ServiceLifetime.Singleton))
        {
            return ServicePositions.Resolve(source, serviceType, matching);
        }

        var scope = source.CreateAsyncScope();
        try
        {
            return ServicePositions.Resolve(scope.ServiceProvider, serviceType, matching);
        }
        finally
        {
            AsyncDisposal.Wait(scope);
        }
    }

    /// <summary>
    /// Groups closed, non-keyed registrations by service type and keeps only the types whose
    /// registrations can all be forwarded. Scoped services cannot be forwarded yet; forwarding only
    /// some registrations of a type would make the positions of the others ambiguous.
    /// </summary>
    private static IEnumerable<IGrouping<Type, ServiceDescriptor>> ForwardableGroups(IEnumerable<ServiceDescriptor> descriptors)
        => descriptors
            .Where(d => !d.IsKeyedService && !d.ServiceType.ContainsGenericParameters)
            .GroupBy(d => d.ServiceType)
            .Where(g => g.All(d => d.Lifetime != ServiceLifetime.Scoped));

    private static List<ServiceDescriptor> Exposed(IReadOnlyList<ServiceDescriptor> hostServices, SplicerOptions options, IReadOnlySet<string> sharedAssemblies)
    {
        bool IsExposedType(Type type)
            => type != typeof(PluginHost)
               && (options.ExposedHostServices.Contains(type) || sharedAssemblies.Contains(type.Assembly.GetName().Name!));

        // Open generics can only be re-registered by implementation type, not by factory or instance.
        var openGenerics = hostServices.Where(d =>
            !d.IsKeyedService
            && d.ServiceType.IsGenericTypeDefinition
            && d.ImplementationType is not null
            && d.Lifetime != ServiceLifetime.Scoped
            && IsExposedType(d.ServiceType));

        return [.. openGenerics, .. ForwardableGroups(hostServices).Where(g => IsExposedType(g.Key)).SelectMany(g => g)];
    }
}
