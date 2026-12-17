using EByte.Splicer.Services;
using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer;

/// <summary>Options for <see cref="PluginHost"/>.</summary>
public sealed class SplicerOptions
{
    /// <summary>
    /// Gets additional assembly names shared by host and plug-ins (loaded from the default context,
    /// never unloaded). EByte.Splicer.Abstractions and Microsoft.Extensions.DependencyInjection(.Abstractions)
    /// are always shared. Put the assemblies that define host service contracts here: every host
    /// service whose type lives in a shared assembly is exposed to plug-ins.
    /// </summary>
    public ISet<string> SharedAssemblies { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets further host service types to expose to plug-ins, e.g. <c>ILoggerFactory</c> or the open
    /// generic <c>ILogger&lt;&gt;</c>. The assemblies of these types are shared automatically.
    /// </summary>
    public ISet<Type> ExposedHostServices { get; } = new HashSet<Type>();

    /// <summary>
    /// Gets or sets a value indicating whether Splicer disposes a plug-in's meters when it unloads the
    /// plug-in, after <see cref="IPlugin.OnStopping"/> and the disposal of its container. A meter is the
    /// plug-in's if the callback of one of its observable instruments is plug-in code and no callback is
    /// code of the host or another plug-in. The runtime keeps every meter until it is disposed, so such a
    /// meter, which libraries like EF Core never dispose, would keep the plug-in in memory. Defaults to true.
    /// </summary>
    public bool DisposePluginMeters { get; set; } = true;

    /// <summary>Gets the services each plug-in gets an instance of its own of; see <see cref="AddPluginService{TService}"/>.</summary>
    internal List<PluginServiceRegistration> PluginServices { get; } = [];

    /// <summary>
    /// Gets the names of all shared assemblies: the ones Splicer always shares, <see cref="SharedAssemblies"/>
    /// and the assemblies of <see cref="ExposedHostServices"/>.
    /// </summary>
    /// <returns>A new set of assembly names.</returns>
    internal HashSet<string> AllSharedAssemblies()
    {
        var shared = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            typeof(IPlugin).Assembly.GetName().Name!,
            typeof(IServiceCollection).Assembly.GetName().Name!,
            typeof(ServiceProvider).Assembly.GetName().Name!,
        };
        shared.UnionWith(SharedAssemblies);
        shared.UnionWith(ExposedHostServices.Select(t => t.Assembly.GetName().Name!));
        shared.UnionWith(PluginServices.Select(r => r.ServiceType.Assembly.GetName().Name!));
        return shared;
    }

    /// <summary>Exposes the host service <typeparamref name="TService"/> to plug-ins.</summary>
    /// <typeparam name="TService">The service type.</typeparam>
    /// <returns>These options, for chaining.</returns>
    public SplicerOptions ExposeHostService<TService>()
    {
        return ExposeHostService(typeof(TService));
    }

    /// <summary>
    /// Exposes a host service to plug-ins. Use this overload for open generic types such as
    /// <c>typeof(ILogger&lt;&gt;)</c>.
    /// </summary>
    /// <param name="serviceType">The service type, closed or open generic.</param>
    /// <returns>These options, for chaining.</returns>
    public SplicerOptions ExposeHostService(Type serviceType)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        ExposedHostServices.Add(serviceType);
        return this;
    }

    /// <summary>
    /// Gives every plug-in its own instance of a host-made service, which the factory creates knowing
    /// which plug-in it is for, such as a store that keeps each plug-in's data apart. Plug-ins inject
    /// it like any other service; the service type's assembly is shared automatically.
    /// </summary>
    /// <remarks>
    /// The instance is a singleton of the plug-in's container, created when first resolved. That
    /// container owns it: unloading the plug-in disposes it. So the factory must return a new instance
    /// on every call, never a host singleton, which the first unload would dispose; and neither the
    /// host nor the instance may keep <see cref="PluginInfo"/> after the unload, as its
    /// <see cref="PluginInfo.Assembly"/> keeps the plug-in in memory. It replaces host and dependency
    /// services of the same type, also for <c>IEnumerable&lt;T&gt;</c>; a plug-in's own registration
    /// replaces it.
    /// </remarks>
    /// <typeparam name="TService">The service type.</typeparam>
    /// <param name="factory">
    /// Creates a plug-in's instance from the host's services (empty if the host has no container) and
    /// the plug-in's identity.
    /// </param>
    /// <returns>These options, for chaining.</returns>
    public SplicerOptions AddPluginService<TService>(Func<IServiceProvider, PluginInfo, TService> factory)
        where TService : class
    {
        ArgumentNullException.ThrowIfNull(factory);
        PluginServices.Add(new PluginServiceRegistration(typeof(TService), (serviceProvider, pluginInfo) =>
        {
            return factory(serviceProvider, pluginInfo);
        }));
        return this;
    }
}
