using EByte.Splicer;
using EByte.Splicer.Samples.HostContracts;
using Microsoft.Extensions.DependencyInjection;

[assembly: SplicerPlugin("24ec9cb0-7c3a-42c7-9c10-4ae3427244e0", "Pipeline")]

namespace EByte.Splicer.Samples.Pipeline;

/// <summary>
/// Uses every <c>IFormatter</c> that is loaded, without depending on the plug-ins that implement it.
/// </summary>
public sealed class PipelinePlugin : IPlugin
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<IPipeline, FormatterPipeline>();
    }

    /// <inheritdoc />
    public void OnStarted(IServiceProvider serviceProvider)
    {
        serviceProvider.GetRequiredService<IPipeline>(); // created now, so it sees all later changes
    }
}
