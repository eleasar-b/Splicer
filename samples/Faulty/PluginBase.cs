using Microsoft.Extensions.DependencyInjection;
using Splicer;

namespace Faulty;

/// <summary>A base class for entry points: Splicer must find entry classes that only inherit <see cref="IPlugin"/>.</summary>
public abstract class PluginBase : IPlugin
{
    /// <inheritdoc />
    public abstract void ConfigureServices(IServiceCollection services);

    /// <inheritdoc />
    public virtual void OnStarted(IServiceProvider services)
    {
    }

    /// <inheritdoc />
    public virtual void OnStopping()
    {
    }
}
