using System.Runtime.CompilerServices;

namespace EByte.Splicer.Extensions;

/// <summary>
/// The <see cref="IExtensions{T}"/> a plug-in gets from its container. The container disposes it
/// when the plug-in is unloaded, which removes all handlers the plug-in forgot to remove.
/// </summary>
/// <typeparam name="T">The extension point.</typeparam>
/// <param name="extensionRegistry">The host's registry.</param>
internal sealed class ExtensionSet<T>(ExtensionRegistry extensionRegistry) : IExtensions<T>, IExtensionSubscriber, IDisposable
    where T : class
{
    private readonly Lock _gateLock = new();
    private EventHandler<ExtensionsChangedEventArgs>? _changed;
    private bool _disposed;

    /// <inheritdoc />
    public event EventHandler<ExtensionsChangedEventArgs>? Changed
    {
        add
        {
            lock (_gateLock)
            {
                if (_disposed || value is null)
                {
                    return;
                }

                var first = _changed is null;
                _changed += value;
                if (first)
                {
                    extensionRegistry.Subscribe(this);
                }
            }
        }

        remove
        {
            lock (_gateLock)
            {
                if (_changed is null)
                {
                    return;
                }

                _changed -= value;
                if (_changed is null)
                {
                    extensionRegistry.Unsubscribe(this);
                }
            }
        }
    }

    /// <inheritdoc />
    public Type ServiceType => typeof(T);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.NoInlining)]
    public IReadOnlyList<T> GetAll()
    {
        return extensionRegistry.GetAll<T>();
    }

    /// <inheritdoc />
    public void Notify(ExtensionsChangedEventArgs extensionsChangedEventArgs, List<Exception> errors)
    {
        EventHandler<ExtensionsChangedEventArgs>? handlers;
        lock (_gateLock)
        {
            handlers = _changed;
        }

        foreach (var handler in handlers?.GetInvocationList() ?? [])
        {
            try
            {
                ((EventHandler<ExtensionsChangedEventArgs>)handler)(this, extensionsChangedEventArgs);
            }
            catch (Exception ex)
            {
                errors.Add(ex);
            }
        }
    }

    /// <summary>Removes all handlers and stops notifications.</summary>
    public void Dispose()
    {
        lock (_gateLock)
        {
            _disposed = true;
            _changed = null;
            extensionRegistry.Unsubscribe(this);
        }
    }
}
