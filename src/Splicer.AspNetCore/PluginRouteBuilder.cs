using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace Splicer.AspNetCore;

/// <summary>
/// The route builder a plug-in's <see cref="IEndpointModule"/>s map on. It collects the plug-in's
/// endpoints in its own data sources instead of the application's, so they can be removed again.
/// </summary>
/// <param name="services">Resolves the plug-in's services first and the host's second.</param>
/// <param name="host">The application's route builder.</param>
internal sealed class PluginRouteBuilder(IServiceProvider services, IEndpointRouteBuilder host) : IEndpointRouteBuilder
{
    /// <inheritdoc />
    public IServiceProvider ServiceProvider { get; } = services;

    /// <inheritdoc />
    public ICollection<EndpointDataSource> DataSources { get; } = [];

    /// <inheritdoc />
    public IApplicationBuilder CreateApplicationBuilder() => host.CreateApplicationBuilder();
}
