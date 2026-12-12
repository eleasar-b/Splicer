using Microsoft.Extensions.DependencyInjection;

namespace Splicer;

/// <summary>
/// Builds each plug-in's own service provider and makes host services and the services of the
/// plug-in's dependencies resolvable in it.
/// </summary>
internal sealed class PluginServiceBuilder
{
    private readonly IServiceProvider? _hostProvider;
    private readonly IReadOnlyList<ServiceDescriptor> _hostDescriptors;
    private readonly ExtensionRegistry _extensions;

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
        _hostDescriptors = hostProvider is null || hostServices is null
            ? []
            : hostServices.Where(d => IsExposed(d, options, sharedAssemblies)).ToList();
    }

    /// <summary>Lets the plug-in register its services and builds its provider.</summary>
    /// <param name="plugin">The plug-in being loaded.</param>
    /// <param name="instance">The plug-in's entry point.</param>
    /// <param name="dependencies">The loaded plug-ins it depends on.</param>
    /// <param name="ownDescriptors">Receives the registrations the plug-in made itself.</param>
    /// <returns>The plug-in's own service provider.</returns>
    public ServiceProvider Build(
        PluginDescriptor plugin,
        IPlugin instance,
        IReadOnlyList<LoadedPlugin> dependencies,
        out IReadOnlyList<ServiceDescriptor> ownDescriptors)
    {
        var services = new ServiceCollection();
        AddHostServices(services);
        foreach (var dependency in Transitive(dependencies))
        {
            AddExportedServices(services, dependency);
        }

        services.AddSingleton(new PluginInfo(plugin.Id, plugin.Directory)
        {
            Assembly = plugin.IsContractPackage ? null : instance.GetType().Assembly,
        });
        services.AddSingleton(_extensions);
        services.AddSingleton(typeof(IExtensions<>), typeof(ExtensionSet<>));

        var firstOwn = services.Count;
        instance.ConfigureServices(services);
        ownDescriptors = services.Skip(firstOwn).ToList();

        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true,
        });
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
            AddForwarders(services, group.Key, group.ToList(), _hostProvider);
        }
    }

    /// <summary>
    /// Makes a dependency's services visible if their service type lives in an assembly the
    /// dependency exports. Calls go straight to the dependency's instances; no proxies, no RPC.
    /// </summary>
    private static void AddExportedServices(IServiceCollection services, LoadedPlugin dependency)
    {
        var exported = dependency.OwnDescriptors
            .Where(IsForwardable)
            .Where(d => dependency.Descriptor.ExportsAssembly(d.ServiceType.Assembly.GetName().Name!))
            .GroupBy(d => d.ServiceType);

        foreach (var group in exported)
        {
            AddForwarders(services, group.Key, group.ToList(), dependency.Services);
        }
    }

    /// <summary>
    /// Adds one registration per source registration, so that both <c>T</c> and
    /// <c>IEnumerable&lt;T&gt;</c> resolve exactly the source's instances.
    /// </summary>
    /// <remarks>
    /// Singletons are forwarded as instances (resolved now). Microsoft DI never disposes instances
    /// it was handed, so unloading a plug-in cannot dispose a singleton that still belongs to the
    /// host or to a dependency. Transients are forwarded through a factory; the consumer's container
    /// then also disposes them, which is fine because Dispose must be idempotent.
    /// </remarks>
    private static void AddForwarders(IServiceCollection services, Type serviceType, List<ServiceDescriptor> sources, IServiceProvider source)
    {
        for (var i = 0; i < sources.Count; i++)
        {
            var index = i;
            object Resolve() => sources.Count == 1
                ? source.GetRequiredService(serviceType)
                : source.GetServices(serviceType).ElementAt(index)!;

            if (sources[i].Lifetime == ServiceLifetime.Singleton)
            {
                services.AddSingleton(serviceType, Resolve());
            }
            else
            {
                services.AddTransient(serviceType, _ => Resolve());
            }
        }
    }

    /// <summary>Keyed and scoped services cannot be forwarded yet.</summary>
    private static bool IsForwardable(ServiceDescriptor descriptor)
        => !descriptor.IsKeyedService
           && descriptor.Lifetime != ServiceLifetime.Scoped
           && !descriptor.ServiceType.ContainsGenericParameters;

    private static bool IsExposed(ServiceDescriptor descriptor, SplicerOptions options, IReadOnlySet<string> sharedAssemblies)
    {
        if (descriptor.IsKeyedService || descriptor.Lifetime == ServiceLifetime.Scoped || descriptor.ServiceType == typeof(PluginHost))
        {
            return false;
        }

        // Open generics can only be re-registered by implementation type, not by factory or instance.
        if (descriptor.ServiceType.IsGenericTypeDefinition && descriptor.ImplementationType is null)
        {
            return false;
        }

        return options.ExposedHostServices.Contains(descriptor.ServiceType)
               || sharedAssemblies.Contains(descriptor.ServiceType.Assembly.GetName().Name!);
    }
}
