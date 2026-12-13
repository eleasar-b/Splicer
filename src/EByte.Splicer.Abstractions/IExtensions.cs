namespace EByte.Splicer;

/// <summary>
/// Gives access to all current implementations of an extension point, across all loaded plug-ins,
/// without depending on each implementer. Inject it into any plug-in service, e.g.
/// <c>IExtensions&lt;IFormatter&gt;</c>.
/// </summary>
/// <typeparam name="T">The extension point, usually an interface from a contract assembly.</typeparam>
/// <remarks>
/// Implementers can be loaded and unloaded at any time. Do not keep the instances returned by
/// <see cref="GetAll"/> in fields: call it again whenever you need them. An instance that is kept
/// after its plug-in was unloaded keeps that plug-in in memory. Handlers of <see cref="Changed"/>
/// are removed automatically when the subscribing plug-in is unloaded.
/// </remarks>
public interface IExtensions<T>
    where T : class
{
    /// <summary>
    /// Raised after a plug-in that implements <typeparamref name="T"/> has been loaded, and before
    /// such a plug-in is unloaded. During <see cref="ExtensionChange.Removed"/> the implementations
    /// are still usable; drop every reference to them.
    /// </summary>
    event EventHandler<ExtensionsChangedEventArgs>? Changed;

    /// <summary>Gets a snapshot of all current implementations, in plug-in load order.</summary>
    /// <returns>
    /// The implementations. Use them right away; do not store the list. Transient and scoped
    /// instances are created for this call and are yours to dispose.
    /// </returns>
    IReadOnlyList<T> GetAll();
}
