using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace EByte.Splicer.Samples.WebHost;

/// <summary>
/// Demo only: opens a controller in the Development environment to requests that send the header
/// <c>X-Splicer-Admin</c>, without authentication. A real application must protect such an API like
/// any other administrative API.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class DevelopmentAdminAttribute : Attribute, IAuthorizationFilter
{
    /// <summary>The header that a request must send.</summary>
    public const string HeaderName = "X-Splicer-Admin";

    /// <summary>Answers 404 outside Development and 400 without the header.</summary>
    /// <param name="context">The authorization filter context.</param>
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (!context.HttpContext.RequestServices.GetRequiredService<IHostEnvironment>().IsDevelopment())
        {
            context.Result = new NotFoundResult();
        }
        else if (!context.HttpContext.Request.Headers.ContainsKey(HeaderName))
        {
            // A custom header cannot be sent cross-site without a CORS preflight, which this app never allows,
            // so another web page open in the developer's browser cannot load or unload plug-ins.
            context.Result = new BadRequestObjectResult($"Send the header {HeaderName}.");
        }
    }
}
