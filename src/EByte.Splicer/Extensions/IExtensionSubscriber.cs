namespace EByte.Splicer.Extensions;

/// <summary>A view on an extension point that has <see cref="IExtensions{T}.Changed"/> handlers.</summary>
internal interface IExtensionSubscriber
{
    /// <summary>Gets the extension point.</summary>
    Type ServiceType { get; }

    /// <summary>Invokes the handlers. Exceptions are collected, not thrown.</summary>
    /// <param name="extensionsChangedEventArgs">The event data.</param>
    /// <param name="errors">Receives the exceptions the handlers threw.</param>
    void Notify(ExtensionsChangedEventArgs extensionsChangedEventArgs, List<Exception> errors);
}
