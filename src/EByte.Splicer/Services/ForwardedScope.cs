using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer.Services;

/// <summary>
/// Creates one forwarded transient service from its registration in the source container (the
/// host's or a dependency's), inside a new scope of that container. The consumer's container owns
/// the service and this object, like any transient: disposing them disposes the service once and the
/// source scope, which holds only the service's dependencies. Without the scope, the source's root
/// provider would keep every disposable dependency it ever created.
/// </summary>
/// <remarks>
/// Like every disposable transient, this object is kept by the container that resolved it until that
/// container is disposed. Resolve forwarded transients from a scope, not from a plug-in's root
/// provider, if they are resolved repeatedly.
/// <para>
/// A transient registered by implementation type is created with <see cref="ActivatorUtilities"/>,
/// which picks its constructor a little differently from the container: it honors
/// <see cref="ActivatorUtilitiesConstructorAttribute"/>, which the container ignores. A class whose
/// constructors only work with the container's choice can fail when forwarded; register it with a
/// factory instead.
/// </para>
/// </remarks>
internal sealed class ForwardedScope : IDisposable, IAsyncDisposable
{
    private AsyncServiceScope? _scope;

    /// <summary>Creates a forwarded transient service for a consumer.</summary>
    /// <param name="consumer">The provider the service is resolved from; it owns the result.</param>
    /// <param name="source">The container that owns the registration.</param>
    /// <param name="registration">The transient registration in <paramref name="source"/>.</param>
    /// <returns>The new service.</returns>
    public static object Create(IServiceProvider consumer, IServiceProvider source, ServiceDescriptor registration)
    {
        var holder = consumer.GetRequiredService<ForwardedScope>();
        var scope = source.CreateAsyncScope();
        holder._scope = scope;
        return registration.ImplementationFactory is { } factory
            ? factory(scope.ServiceProvider)
            : ActivatorUtilities.CreateInstance(scope.ServiceProvider, registration.ImplementationType!);
    }

    /// <summary>Disposes the source scope and with it the service's dependencies.</summary>
    public void Dispose() => _scope?.Dispose();

    /// <summary>Disposes the source scope and with it the service's dependencies.</summary>
    /// <returns>A task that completes when the scope is disposed.</returns>
    public ValueTask DisposeAsync() => _scope?.DisposeAsync() ?? ValueTask.CompletedTask;
}
