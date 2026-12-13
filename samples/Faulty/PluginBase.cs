using EByte.Splicer;
using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer.Samples.Faulty;

/// <summary>
/// A generic base class for entry points that registers and starts one service: Splicer must find
/// entry classes that only inherit <see cref="IPlugin"/>, also through a generic base class.
/// </summary>
/// <typeparam name="TService">The service to register as a singleton and create on start.</typeparam>
public abstract class PluginBase<TService> : IPlugin
    where TService : class
{
    /// <inheritdoc />
    public virtual void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<TService>();
    }

    /// <inheritdoc />
    public virtual void OnStarted(IServiceProvider serviceProvider)
    {
        serviceProvider.GetRequiredService<TService>();
    }

    /// <inheritdoc />
    public virtual void OnStopping()
    {
    }
}
