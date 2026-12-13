using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer.Tests.Support;

/// <summary>
/// Lets a test choose the registrations of a plug-in written by <see cref="PluginEmitter"/>: the
/// emitted <see cref="IPlugin.ConfigureServices"/> calls <see cref="Configure"/>.
/// </summary>
public static class EmittedPluginServices
{
    /// <summary>Gets or sets the registrations the next emitted plug-ins make; null for none.</summary>
    public static Action<IServiceCollection>? Registrations { get; set; }

    /// <summary>Adds the registrations chosen by the test.</summary>
    /// <param name="services">The plug-in's services.</param>
    public static void Configure(IServiceCollection services)
    {
        Registrations?.Invoke(services);
    }
}
