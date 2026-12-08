namespace Splicer;

/// <summary>
/// Einstiegspunkt eines Plug-ins. Jede Plug-in-Assembly enthält genau eine öffentliche,
/// nicht-abstrakte Klasse mit parameterlosem Konstruktor, die dieses Interface implementiert.
/// </summary>
public interface IPlugin
{
    /// <summary>Wird nach dem Laden aufgerufen. Hier registriert das Plug-in seine Services.</summary>
    void Start(IPluginContext context);

    /// <summary>
    /// Wird vor dem Entladen aufgerufen. Das Plug-in muss hier alles lösen, was es am Leben hält:
    /// Event-Abos auf Host-Objekte, Timer, Threads, Referenzen auf Services anderer Plug-ins.
    /// </summary>
    void Stop();
}
