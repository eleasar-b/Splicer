using Microsoft.Extensions.DependencyInjection;
using Splicer;
using Splicer.AspNetCore;

namespace SlowApi;

/// <summary>A plug-in with a slow endpoint, to show that unloading waits for in-flight requests.</summary>
public sealed class SlowApiPlugin : IPlugin
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
        => services.AddSingleton<IEndpointModule, SlowEndpoints>();
}
