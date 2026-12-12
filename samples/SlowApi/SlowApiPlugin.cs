using Microsoft.Extensions.DependencyInjection;
using Splicer;

namespace SlowApi;

/// <summary>A plug-in with a slow controller, to show that unloading waits for in-flight requests.</summary>
public sealed class SlowApiPlugin : IPlugin
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
    {
    }
}
