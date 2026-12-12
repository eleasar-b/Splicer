using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Splicer.AspNetCore;

namespace SlowApi;

/// <summary>Maps <c>GET /slow/{milliseconds}</c>, which answers after the given delay.</summary>
public sealed class SlowEndpoints : IEndpointModule
{
    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
        => endpoints.MapGet("/slow/{milliseconds:int}", async (int milliseconds) =>
        {
            await Task.Delay(milliseconds);
            return $"Waited {milliseconds} ms";
        });
}
