using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer.Loading;

/// <summary>
/// Stands in for the entry point of a contract package: a folder that only contains contract
/// assemblies, so that several plug-ins can implement and use the same contracts.
/// </summary>
internal sealed class ContractPackage : IPlugin
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
    {
    }
}
