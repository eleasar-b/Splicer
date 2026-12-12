using Microsoft.AspNetCore.Routing;

namespace Splicer.AspNetCore;

/// <summary>
/// Adds a plug-in's endpoints to the host's ASP.NET Core application. Register implementations in
/// <c>IPlugin.ConfigureServices</c>, for example
/// <c>services.AddSingleton&lt;IEndpointModule, TodoEndpoints&gt;()</c>. The host maps them when the
/// plug-in is loaded and removes them again before it is unloaded.
/// </summary>
/// <remarks>
/// Use the Minimal API methods (<c>MapGet</c>, <c>MapPost</c>, <c>MapGroup</c> ...) on the builder.
/// Handler parameters are resolved from a per-request scope of the plug-in's own container first and
/// from the host's request services second, so a handler can inject the plug-in's services as well
/// as host services.
/// </remarks>
public interface IEndpointModule
{
    /// <summary>Maps the plug-in's endpoints. Called once, when the plug-in is loaded.</summary>
    /// <param name="endpoints">The builder to map the endpoints on.</param>
    void MapEndpoints(IEndpointRouteBuilder endpoints);
}
