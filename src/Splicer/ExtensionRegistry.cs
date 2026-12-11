namespace Splicer;

/// <summary>
/// Finds the implementations of extension points and tells subscribers when implementers come and
/// go. Holds subscribers only while they have handlers, so it never keeps an unloaded plug-in alive.
/// </summary>
/// <param name="resolve">Returns all current implementations of a service type, in load order.</param>
internal sealed class ExtensionRegistry(Func<Type, IReadOnlyList<object>> resolve)
{
    private readonly Lock _gate = new();
    private readonly List<IExtensionSubscriber> _subscribers = [];

    /// <summary>Gets all current implementations of <typeparamref name="T"/>.</summary>
    /// <typeparam name="T">The extension point.</typeparam>
    /// <returns>A snapshot of the implementations.</returns>
    public IReadOnlyList<T> GetAll<T>()
        where T : class
        => resolve(typeof(T)).Cast<T>().ToList();

    /// <summary>Starts sending notifications to a subscriber.</summary>
    /// <param name="subscriber">The subscriber.</param>
    public void Subscribe(IExtensionSubscriber subscriber)
    {
        lock (_gate)
        {
            _subscribers.Add(subscriber);
        }
    }

    /// <summary>Stops sending notifications to a subscriber.</summary>
    /// <param name="subscriber">The subscriber.</param>
    public void Unsubscribe(IExtensionSubscriber subscriber)
    {
        lock (_gate)
        {
            _subscribers.Remove(subscriber);
        }
    }

    /// <summary>Notifies the subscribers of every extension point the plug-in implements.</summary>
    /// <param name="plugin">The plug-in that was loaded or is being unloaded.</param>
    /// <param name="change">What happened.</param>
    /// <returns>The exceptions the handlers threw.</returns>
    public List<Exception> Notify(LoadedPlugin plugin, ExtensionChange change)
    {
        List<IExtensionSubscriber> affected;
        lock (_gate)
        {
            affected = _subscribers.Where(s => plugin.OwnServiceTypes.Contains(s.ServiceType)).ToList();
        }

        var errors = new List<Exception>();
        var args = new ExtensionsChangedEventArgs(plugin.Id, change);
        foreach (var subscriber in affected)
        {
            subscriber.Notify(args, errors);
        }

        return errors;
    }
}
