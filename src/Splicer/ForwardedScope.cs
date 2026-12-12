using Microsoft.Extensions.DependencyInjection;

namespace Splicer;

/// <summary>
/// Resolves one forwarded transient service in a scope of the source container (the host's or a
/// dependency's). The consumer's container tracks this object like any disposable transient and
/// disposes it together with the scope that resolved the service, which disposes the source scope
/// too. Without it, the source's root provider would keep every disposable transient it ever created.
/// </summary>
internal sealed class ForwardedScope : IDisposable
{
    private IServiceScope? _scope;

    /// <summary>Resolves a service from a new scope of <paramref name="source"/>.</summary>
    /// <param name="source">The container that owns the registration.</param>
    /// <param name="serviceType">The service type.</param>
    /// <param name="fromEnd">The registration's position counted from the last one (1 = last).</param>
    /// <returns>The service.</returns>
    public object Resolve(IServiceProvider source, Type serviceType, int fromEnd)
    {
        _scope = source.CreateScope();
        var all = _scope.ServiceProvider.GetServices(serviceType).ToList();
        return all[all.Count - fromEnd]!;
    }

    /// <summary>Disposes the source scope and with it the forwarded service.</summary>
    public void Dispose() => _scope?.Dispose();
}
