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
}
