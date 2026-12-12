using Formatting.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Samples.HostContracts;
using Splicer;

[assembly: SplicerPlugin("7978b131-089a-4b15-8d07-2e222741cecd", "UpperCase")]

namespace UpperCase;

/// <summary>One of several plug-ins that implement <see cref="IFormatter"/> from the Formatting contract package.</summary>
public sealed class UpperCasePlugin : IPlugin
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<IFormatter, UpperCaseFormatter>();
        services.AddSingleton<ICommand, UpperCaseCommand>();
    }
}
