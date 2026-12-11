namespace Splicer;

public sealed class SplicerOptions
{
    /// <summary>
    /// Additional assembly names shared by host and plug-ins (loaded from the default context, never
    /// unloaded). Splicer.Abstractions and Microsoft.Extensions.DependencyInjection(.Abstractions)
    /// are always shared. Put the assemblies that define host service contracts here: every host
    /// service whose type lives in a shared assembly is exposed to plug-ins.
    /// </summary>
    public ISet<string> SharedAssemblies { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Further host service types to expose to plug-ins, e.g. framework types such as
    /// <c>ILoggerFactory</c> or <c>IConfiguration</c>.
    /// </summary>
    public ISet<Type> ExposedHostServices { get; } = new HashSet<Type>();

    /// <summary>Exposes the host service <typeparamref name="TService"/> to plug-ins.</summary>
    public SplicerOptions ExposeHostService<TService>()
    {
        ExposedHostServices.Add(typeof(TService));
        return this;
    }
}
