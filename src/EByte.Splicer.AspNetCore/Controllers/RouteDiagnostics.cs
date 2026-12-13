using Microsoft.AspNetCore.Http.Metadata;

namespace EByte.Splicer.AspNetCore.Controllers;

/// <summary>Keeps the route template of a plug-in endpoint for logging and metrics after the request.</summary>
/// <param name="route">The route template.</param>
internal sealed class RouteDiagnostics(string route) : IRouteDiagnosticsMetadata
{
    /// <inheritdoc />
    public string Route { get; } = route;
}
