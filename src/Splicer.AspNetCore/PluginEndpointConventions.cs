using Microsoft.AspNetCore.Builder;

namespace Splicer.AspNetCore;

/// <summary>
/// The conventions the host added to all plug-in endpoints. They are applied to each plug-in's
/// route group when the plug-in's endpoints are mapped.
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

    /// <summary>Adds all conventions to a plug-in's route group.</summary>
    /// <param name="group">The plug-in's route group.</param>
    public void ApplyTo(IEndpointConventionBuilder group)
    {
        lock (_gate)
        {
            _conventions.ForEach(group.Add);
            _finallyConventions.ForEach(group.Finally);
        }
    }
}
