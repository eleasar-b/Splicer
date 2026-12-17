using System.Diagnostics;
using EByte.Splicer.Extensions;
using EByte.Splicer.Lifecycle;
using EByte.Splicer.Loading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace EByte.Splicer.Services;

/// <summary>
/// Builds each plug-in's own service provider and makes host services and the services of the
/// plug-in's dependencies resolvable in it.
/// </summary>
internal sealed class PluginServiceBuilder
{
    private readonly IServiceProvider? _hostServiceProvider;
    private readonly IReadOnlyList<ServiceDescriptor> _hostDescriptors;
    private readonly IReadOnlyList<ServiceDescriptor> _allHostDescriptors;
    private readonly ExtensionRegistry _extensionRegistry;
    private readonly Dictionary<Type, List<object?>> _hostSingletons = [];
    private readonly IReadOnlyList<PluginServiceRegistration> _pluginServices;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="hostServiceProvider">The host's provider, or null if the host has no services.</param>
    /// <param name="hostServices">The host's registrations, needed because a provider cannot be enumerated.</param>
    /// <param name="splicerOptions">Decides which host services are exposed.</param>
    /// <param name="sharedAssemblies">Assemblies shared by host and plug-ins.</param>
    /// <param name="extensionRegistry">Provides <see cref="IExtensions{T}"/> to plug-ins.</param>
    public PluginServiceBuilder(
        IServiceProvider? hostServiceProvider,
        IEnumerable<ServiceDescriptor>? hostServices,
        SplicerOptions splicerOptions,
        IReadOnlySet<string> sharedAssemblies,
        ExtensionRegistry extensionRegistry)
    {
        _hostServiceProvider = hostServiceProvider;
        _extensionRegistry = extensionRegistry;
        _pluginServices = [.. splicerOptions.PluginServices];
        _allHostDescriptors = hostServiceProvider is null || hostServices is null ? [] : hostServices.ToList();
        _hostDescriptors = Exposed(_allHostDescriptors, splicerOptions, sharedAssemblies);
        CreateHostSingletons();
    }

    /// <summary>Lets the plug-in register its services and builds its provider.</summary>
    /// <param name="pluginDescriptor">The plug-in being loaded.</param>
    /// <param name="plugin">The plug-in's entry point.</param>
    /// <param name="dependencies">The loaded plug-ins it depends on.</param>
    /// <param name="ownDescriptors">Receives the registrations the plug-in made itself.</param>
    /// <param name="allDescriptors">Receives all registrations of the plug-in's container, in order.</param>
    /// <returns>The plug-in's own service provider.</returns>
    public ServiceProvider Build(
        PluginDescriptor pluginDescriptor,
        IPlugin plugin,
        IReadOnlyList<LoadedPlugin> dependencies,
        out IReadOnlyList<ServiceDescriptor> ownDescriptors,
        out IReadOnlyList<ServiceDescriptor> allDescriptors)
    {
        var serviceCollection = new ServiceCollection();
        AddHostServices(serviceCollection);
        foreach (var dependencyLoadedPlugin in Transitive(dependencies))
        {
            AddExportedServices(serviceCollection, dependencyLoadedPlugin);
        }

        serviceCollection.AddSingleton(new PluginInfo(pluginDescriptor.Id, pluginDescriptor.Key, pluginDescriptor.Directory)
        {
            Assembly = pluginDescriptor.IsContractPackage ? null : plugin.GetType().Assembly,
        });
        var factoryServiceProvider = _hostServiceProvider ?? EmptyServiceProvider.Instance;
        foreach (var pluginServiceRegistration in _pluginServices)
        {
            // Replaces a host or dependency service of the same type, also for IEnumerable<T>.
            serviceCollection.RemoveAll(pluginServiceRegistration.ServiceType);
            serviceCollection.AddSingleton(pluginServiceRegistration.ServiceType, serviceProvider =>
            {
                return pluginServiceRegistration.Factory(factoryServiceProvider, serviceProvider.GetRequiredService<PluginInfo>());
            });
        }

        serviceCollection.AddSingleton(_extensionRegistry);
        serviceCollection.AddSingleton(typeof(IExtensions<>), typeof(ExtensionSet<>));
        serviceCollection.AddTransient<ForwardedScope>();

        // By reference, not by position: ConfigureServices may also remove registrations.
        var existing = new HashSet<ServiceDescriptor>(serviceCollection, ReferenceEqualityComparer.Instance);
        plugin.ConfigureServices(serviceCollection);
        ownDescriptors = serviceCollection.Where(d => !existing.Contains(d)).ToList();
        allDescriptors = serviceCollection.ToList();

        return serviceCollection.BuildServiceProvider(new ServiceProviderOptions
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
                if (SnapshotSingletons(_hostServiceProvider!, type, ServicePositions.Matching(_allHostDescriptors, type)) is { } instances)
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
        while (stack.TryPop(out var loadedPlugin))
        {
            if (!seen.Add(loadedPlugin))
            {
                continue;
            }

            yield return loadedPlugin;
            foreach (var dependencyLoadedPlugin in loadedPlugin.Dependencies)
            {
                stack.Push(dependencyLoadedPlugin);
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
        if (_hostServiceProvider is null)
        {
            return;
        }

        foreach (var openGenericServiceDescriptor in _hostDescriptors.Where(d => d.ServiceType.IsGenericTypeDefinition))
        {
            services.Add(openGenericServiceDescriptor);
        }

        foreach (var group in _hostDescriptors.Where(d => !d.ServiceType.IsGenericTypeDefinition).GroupBy(d => d.ServiceType))
        {
            var snapshot = _hostSingletons.GetValueOrDefault(group.Key);
            AddForwarders(services, group.Key, group.ToList(), _allHostDescriptors, _hostServiceProvider, snapshot);
        }
    }

    /// <summary>
    /// Makes a dependency's services visible if their service type lives in an assembly the
    /// dependency exports. Calls go straight to the dependency's instances; no proxies, no RPC.
    /// </summary>
    private static void AddExportedServices(IServiceCollection services, LoadedPlugin dependencyLoadedPlugin)
    {
        var exported = ForwardableGroups(dependencyLoadedPlugin.OwnDescriptors)
            .Where(g => dependencyLoadedPlugin.Descriptor.ExportsAssembly(g.Key.Assembly.GetName().Name!));

        foreach (var group in exported)
        {
            AddForwarders(services, group.Key, group.ToList(), dependencyLoadedPlugin.AllDescriptors, dependencyLoadedPlugin.Services);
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
        IServiceProvider sourceServiceProvider,
        List<object?>? singletons = null)
    {
        var matching = ServicePositions.Matching(allSourceDescriptors, serviceType);
        if (singletons is null && sources.Any(d => d.Lifetime == ServiceLifetime.Singleton && d.ImplementationInstance is null))
        {
            singletons = SnapshotSingletons(sourceServiceProvider, serviceType, matching);
            if (singletons is null)
            {
                Trace.TraceWarning($"Splicer: '{serviceType}' is not forwarded: its registrations do not match the instances the container returns.");
                return;
            }
        }

        foreach (var registrationServiceDescriptor in sources)
        {
            if (registrationServiceDescriptor.Lifetime == ServiceLifetime.Singleton)
            {
                services.AddSingleton(serviceType, registrationServiceDescriptor.ImplementationInstance ?? singletons![matching.IndexOf(registrationServiceDescriptor)]!);
            }
            else
            {
                services.AddTransient(serviceType, sp => ForwardedScope.Create(sp, sourceServiceProvider, registrationServiceDescriptor));
            }
        }
    }

    /// <summary>
    /// Resolves all instances of a type to pick the singletons from. If other lifetimes are registered
    /// for the type too, this happens in a scope that is disposed again, so the source's root
    /// provider does not keep the transients created along the way, and scoped ones resolve at all.
    /// </summary>
    private static List<object?>? SnapshotSingletons(IServiceProvider sourceServiceProvider, Type serviceType, List<ServiceDescriptor> matching)
    {
        if (matching.All(d => d.Lifetime == ServiceLifetime.Singleton))
        {
            return ServicePositions.Resolve(sourceServiceProvider, serviceType, matching);
        }

        var asyncServiceScope = sourceServiceProvider.CreateAsyncScope();
        try
        {
            return ServicePositions.Resolve(asyncServiceScope.ServiceProvider, serviceType, matching);
        }
        finally
        {
            AsyncDisposal.Wait(asyncServiceScope);
        }
    }

    /// <summary>
    /// Groups closed, non-keyed registrations by service type and keeps only the types whose
    /// registrations can all be forwarded. Scoped services cannot be forwarded yet; forwarding only
    /// some registrations of a type would make the positions of the others ambiguous.
    /// </summary>
    private static IEnumerable<IGrouping<Type, ServiceDescriptor>> ForwardableGroups(IEnumerable<ServiceDescriptor> descriptors)
    {
        return descriptors
            .Where(d => !d.IsKeyedService && !d.ServiceType.ContainsGenericParameters)
            .GroupBy(d => d.ServiceType)
            .Where(g => g.All(d => d.Lifetime != ServiceLifetime.Scoped));
    }

    private static List<ServiceDescriptor> Exposed(IReadOnlyList<ServiceDescriptor> hostServices, SplicerOptions splicerOptions, IReadOnlySet<string> sharedAssemblies)
    {
        bool IsExposedType(Type type)
        {
            return type != typeof(PluginHost)
                   && (splicerOptions.ExposedHostServices.Contains(type) || sharedAssemblies.Contains(type.Assembly.GetName().Name!));
        }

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
