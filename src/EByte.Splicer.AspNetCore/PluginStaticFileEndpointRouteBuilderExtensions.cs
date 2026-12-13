using EByte.Splicer.AspNetCore.StaticFiles;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace EByte.Splicer.AspNetCore;

/// <summary>Serves the static files that plug-ins ship, such as their frontends.</summary>
public static class PluginStaticFileEndpointRouteBuilderExtensions
{
    /// <summary>
    /// Serves each loaded plug-in's <c>wwwroot</c> folder at <c>{pathPrefix}/{key}/</c>, such as
    /// <c>/apps/ebyte.postgres/index.js</c>. The key is matched case-insensitively; the lower-case
    /// form is the canonical one. Files of a plug-in that is being unloaded or is gone get 404.
    /// Responses carry <c>Cache-Control: no-cache</c> and an <c>ETag</c> that changes with every new
    /// file, so browsers revalidate and never keep an old version after a reload. Unknown file types
    /// get 404, like with the static file middleware.
    /// </summary>
    /// <param name="endpoints">The application's endpoint route builder, usually the <c>WebApplication</c>.</param>
    /// <param name="pathPrefix">The URL path below which the plug-ins' files are served. Defaults to <c>/apps</c>.</param>
    /// <returns>A builder for conventions on the file endpoint, such as <c>RequireAuthorization()</c>.</returns>
    /// <exception cref="InvalidOperationException"><c>AddSplicer</c> has not been called.</exception>
    public static IEndpointConventionBuilder MapPluginStaticFiles(this IEndpointRouteBuilder endpoints, string pathPrefix = "/apps")
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(pathPrefix);
        var pluginHost = endpoints.ServiceProvider.GetService<PluginHost>()
            ?? throw new InvalidOperationException("Call services.AddSplicer() before MapPluginStaticFiles().");

        var logger = endpoints.ServiceProvider.GetService<ILoggerFactory>()?.CreateLogger("EByte.Splicer.AspNetCore") ?? NullLogger.Instance;
        var pluginStaticFiles = new PluginStaticFiles(pluginHost, logger);
        return endpoints.MapMethods(
            $"{pathPrefix.TrimEnd('/')}/{{plugin}}/{{**path}}",
            [HttpMethods.Get, HttpMethods.Head],
            (HttpContext context, string plugin, string? path) => pluginStaticFiles.Serve(context, plugin, path));
    }
}
