using EByte.Splicer;
using EByte.Splicer.Samples.Formatting.Contracts;
using EByte.Splicer.Samples.HostContracts;
using Microsoft.Extensions.DependencyInjection;

[assembly: SplicerPlugin("ea7751ba-9a6d-4d96-9774-487aeaefc20c", "Reverse")]

namespace EByte.Splicer.Samples.Reverse;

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
