using Microsoft.AspNetCore.Builder;

namespace EByte.Splicer.AspNetCore.Controllers;

/// <summary>
/// The conventions the host added to all plug-in controllers. MVC applies them to the endpoints of
/// plug-in controllers whenever it builds its endpoints.
/// </summary>
internal sealed class PluginEndpointConventions : IEndpointConventionBuilder
{
    private readonly Lock _gateLock = new();
    private readonly List<Action<EndpointBuilder>> _conventions = [];
    private readonly List<Action<EndpointBuilder>> _finallyConventions = [];

    /// <inheritdoc />
    public void Add(Action<EndpointBuilder> convention)
    {
        ArgumentNullException.ThrowIfNull(convention);
        lock (_gateLock)
        {
            _conventions.Add(convention);
        }
    }

    /// <inheritdoc />
    public void Finally(Action<EndpointBuilder> finallyConvention)
    {
        ArgumentNullException.ThrowIfNull(finallyConvention);
        lock (_gateLock)
        {
            _finallyConventions.Add(finallyConvention);
        }
    }

    /// <summary>Applies the ordinary conventions to one endpoint, of a plug-in controller.</summary>
    /// <param name="endpointBuilder">The endpoint's builder.</param>
    public void Apply(EndpointBuilder endpointBuilder)
    {
        lock (_gateLock)
        {
            _conventions.ForEach(c => c(endpointBuilder));
        }
    }

    /// <summary>
    /// Applies the "finally" conventions to one endpoint, of a plug-in controller. Runs as a finally
    /// convention of MVC's endpoints, after all ordinary conventions.
    /// </summary>
    /// <param name="endpointBuilder">The endpoint's builder.</param>
    public void ApplyFinally(EndpointBuilder endpointBuilder)
    {
        lock (_gateLock)
        {
            _finallyConventions.ForEach(c => c(endpointBuilder));
        }
    }
}
