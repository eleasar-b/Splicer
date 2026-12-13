using EByte.Splicer;
using Microsoft.Extensions.DependencyInjection;

[assembly: SplicerPlugin("bf8b426f-2aec-47c0-9f08-73ada576c7fb", "SlowApi")]

namespace EByte.Splicer.Samples.SlowApi;

/// <summary>A plug-in with a slow controller, to show that unloading waits for in-flight requests.</summary>
public sealed class SlowApiPlugin : IPlugin
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
    {
    }
}
