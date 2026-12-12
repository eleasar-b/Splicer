using Formatting.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Samples.HostContracts;
using Splicer;

[assembly: SplicerPlugin("ea7751ba-9a6d-4d96-9774-487aeaefc20c", "Reverse")]

namespace Reverse;

/// <summary>One of several plug-ins that implement <see cref="IFormatter"/> from the Formatting contract package.</summary>
public sealed class ReversePlugin : IPlugin
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<IFormatter, ReverseFormatter>();
        services.AddSingleton<ICommand, ReverseCommand>();
    }
}
