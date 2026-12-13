using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using EByte.Splicer.Loading;

namespace EByte.Splicer.Extensions;

/// <summary>
/// Finds the implementations of extension points and tells subscribers when implementers come and
/// go. Holds subscribers only while they have handlers, so it never keeps an unloaded plug-in alive.
/// </summary>
/// <param name="resolve">Returns all current implementations of a service type, in load order.</param>
internal sealed class ExtensionRegistry(Func<Type, IReadOnlyList<object>> resolve)
{
    private readonly Lock _gateLock = new();
    private readonly List<IExtensionSubscriber> _subscribers = [];

    /// <summary>Gets all current implementations of <typeparamref name="T"/>.</summary>
    /// <typeparam name="T">The extension point.</typeparam>
    /// <returns>A snapshot of the implementations.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public IReadOnlyList<T> GetAll<T>()
        where T : class
    {
        return resolve(typeof(T)).Cast<T>().ToList();
    }

    /// <summary>Creates a view for the host. The extension point must not come from a plug-in.</summary>
    /// <typeparam name="T">The extension point.</typeparam>
    /// <returns>The view.</returns>
    /// <exception cref="ArgumentException">
    /// <typeparamref name="T"/> comes from a plug-in's load context: the host's view would keep that
    /// plug-in's contract in memory after it is unloaded.
    /// </exception>
    public IExtensions<T> CreateForHost<T>()
        where T : class
    {
        if (ComesFromPlugin(typeof(T)))
        {
            throw new ArgumentException(
                $"{typeof(T).FullName} comes from a plug-in. The host can only watch extension points from shared assemblies.",
                nameof(T));
        }

        return new ExtensionSet<T>(this);
    }

    /// <summary>Checks a type, its generic arguments and its element type for collectible assemblies.</summary>
    private static bool ComesFromPlugin(Type type)
    {
        return AssemblyLoadContext.GetLoadContext(type.Assembly)?.IsCollectible == true
               || (type.HasElementType && ComesFromPlugin(type.GetElementType()!))
               || (type.IsConstructedGenericType && type.GenericTypeArguments.Any(ComesFromPlugin));
    }

    /// <summary>Starts sending notifications to a subscriber.</summary>
    /// <param name="extensionSubscriber">The subscriber.</param>
    public void Subscribe(IExtensionSubscriber extensionSubscriber)
    {
        lock (_gateLock)
        {
            _subscribers.Add(extensionSubscriber);
        }
    }

    /// <summary>Stops sending notifications to a subscriber.</summary>
    /// <param name="extensionSubscriber">The subscriber.</param>
    public void Unsubscribe(IExtensionSubscriber extensionSubscriber)
    {
        lock (_gateLock)
        {
            _subscribers.Remove(extensionSubscriber);
        }
    }

    /// <summary>Notifies the subscribers of every extension point the plug-in implements.</summary>
    /// <param name="loadedPlugin">The plug-in that was loaded or is being unloaded.</param>
    /// <param name="extensionChange">What happened.</param>
    /// <returns>The exceptions the handlers threw.</returns>
    public List<Exception> Notify(LoadedPlugin loadedPlugin, ExtensionChange extensionChange)
    {
        List<IExtensionSubscriber> affected;
        lock (_gateLock)
        {
            affected = _subscribers.Where(s => loadedPlugin.Registers(s.ServiceType)).ToList();
        }

        var errors = new List<Exception>();
        var extensionsChangedEventArgs = new ExtensionsChangedEventArgs(loadedPlugin.Key, extensionChange);
        foreach (var extensionSubscriber in affected)
        {
            extensionSubscriber.Notify(extensionsChangedEventArgs, errors);
        }

        return errors;
    }
}
