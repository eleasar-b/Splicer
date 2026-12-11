using Microsoft.Extensions.DependencyInjection;
using Samples.HostContracts;
using Splicer;

namespace Pipeline;

/// <summary>
/// Uses every <c>IFormatter</c> that is loaded, without depending on the plug-ins that implement it.
/// </summary>
public sealed class PipelinePlugin : IPlugin
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
        => services.AddSingleton<IPipeline, FormatterPipeline>();

    /// <inheritdoc />
    public void OnStarted(IServiceProvider services)
        => services.GetRequiredService<IPipeline>(); // created now, so it sees all later changes
}
