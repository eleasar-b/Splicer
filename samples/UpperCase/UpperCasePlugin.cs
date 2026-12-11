using Formatting.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Samples.HostContracts;
using Splicer;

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
