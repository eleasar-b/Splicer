namespace Splicer;

/// <summary>Die Sicht eines Plug-ins auf den Host.</summary>
public interface IPluginContext
{
    /// <summary>Id dieses Plug-ins aus dem Manifest.</summary>
    string PluginId { get; }

    /// <summary>
    /// Stellt einen Service für andere Plug-ins bereit. Der Service-Typ sollte in einer
    /// exportierten Contract-Assembly liegen, damit abhängige Plug-ins denselben Typ sehen.
    /// Beim Entladen des Plug-ins wird die Registrierung automatisch entfernt.
    /// </summary>
    void Provide<TService>(TService implementation) where TService : class;

    /// <summary>
    /// Holt einen Service eines Plug-ins, von dem dieses Plug-in im Manifest abhängt.
    /// </summary>
    TService Require<TService>() where TService : class;

    /// <summary>Wie <see cref="Require{TService}"/>, liefert aber null, wenn kein Anbieter existiert.</summary>
    TService? Find<TService>() where TService : class;
}
