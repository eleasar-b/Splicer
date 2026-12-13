using Microsoft.AspNetCore.Builder;

namespace EByte.Splicer.AspNetCore.Controllers;

/// <summary>
/// The conventions the host added to all plug-in controllers. MVC applies them to the endpoints of
/// plug-in controllers whenever it builds its endpoints.
/// </summary>
internal sealed class PluginEndpointConventions : IEndpointConventionBuilder
{
    private readonly Lock _gate = new();
    private readonly List<Action<EndpointBuilder>> _conventions = [];
    private readonly List<Action<EndpointBuilder>> _finallyConventions = [];

    /// <inheritdoc />
    public void Add(Action<EndpointBuilder> convention)
    {
        ArgumentNullException.ThrowIfNull(convention);
        lock (_gate)
        {
            _conventions.Add(convention);
        }
    }

    /// <inheritdoc />
    public void Finally(Action<EndpointBuilder> finallyConvention)
    {
        ArgumentNullException.ThrowIfNull(finallyConvention);
        lock (_gate)
        {
            _finallyConventions.Add(finallyConvention);
        }
    }

    /// <summary>Applies the ordinary conventions to one endpoint, of a plug-in controller.</summary>
    /// <param name="builder">The endpoint's builder.</param>
    public void Apply(EndpointBuilder builder)
    {
        lock (_gate)
        {
            _conventions.ForEach(c => c(builder));
        }
    }

    /// <summary>
    /// Applies the "finally" conventions to one endpoint, of a plug-in controller. Runs as a finally
    /// convention of MVC's endpoints, after all ordinary conventions.
    /// </summary>
    /// <param name="builder">The endpoint's builder.</param>
    public void ApplyFinally(EndpointBuilder builder)
    {
        lock (_gate)
        {
            _finallyConventions.ForEach(c => c(builder));
        }
    }
}
