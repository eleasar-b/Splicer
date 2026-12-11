namespace Splicer;

/// <summary>
/// Entry point of a plug-in. Every plug-in assembly contains exactly one public, non-abstract
/// class with a parameterless constructor that implements this interface.
/// </summary>
public interface IPlugin
{
    /// <summary>Called after loading. This is where the plug-in registers its services.</summary>
    void Start(IPluginContext context);

    /// <summary>
    /// Called before unloading. The plug-in must release everything that keeps it alive here:
    /// event subscriptions on host objects, timers, threads, references to other plug-ins' services.
    /// </summary>
    void Stop();
}
