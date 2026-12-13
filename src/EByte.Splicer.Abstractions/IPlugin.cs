using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer;

/// <summary>
/// Entry point of a plug-in. Every plug-in assembly contains exactly one public, non-abstract
/// class with a parameterless constructor that implements this interface.
/// </summary>
/// <remarks>
/// Each plug-in gets its own <see cref="IServiceProvider"/>. Its constructors can inject
/// <list type="bullet">
///   <item>services the host exposes (see <c>SplicerOptions</c>),</item>
///   <item>services of other plug-ins whose service type lives in a contract assembly
///         (<see cref="SplicerContractAttribute"/>) that this plug-in references,</item>
///   <item>its own services and <see cref="PluginInfo"/>.</item>
/// </list>
/// </remarks>
public interface IPlugin
{
    /// <summary>Registers the plug-in's services. Called once, before the plug-in's provider is built.</summary>
    /// <param name="services">The plug-in's own service collection.</param>
    void ConfigureServices(IServiceCollection services);

    /// <summary>Called after the plug-in's service provider has been built.</summary>
    /// <param name="serviceProvider">The plug-in's own service provider.</param>
    void OnStarted(IServiceProvider serviceProvider)
    {
    }

    /// <summary>
    /// Called before unloading, before the plug-in's service provider is disposed. The plug-in must
    /// release everything that keeps it alive here: event subscriptions on host objects, timers,
    /// threads. Services implementing <see cref="IDisposable"/> are disposed by the provider.
    /// </summary>
    void OnStopping()
    {
    }
}
