namespace Splicer;

/// <summary>A plug-in's view of the host.</summary>
public interface IPluginContext
{
    /// <summary>This plug-in's id from its manifest.</summary>
    string PluginId { get; }

    /// <summary>
    /// Provides a service to other plug-ins. The service type should live in an exported
    /// contract assembly so that dependent plug-ins see the same type.
    /// The registration is removed automatically when the plug-in is unloaded.
    /// </summary>
    void Provide<TService>(TService implementation) where TService : class;

    /// <summary>
    /// Gets a service from a plug-in that this plug-in depends on in its manifest.
    /// </summary>
    TService Require<TService>() where TService : class;

    /// <summary>Like <see cref="Require{TService}"/>, but returns null if no provider exists.</summary>
    TService? Find<TService>() where TService : class;
}
