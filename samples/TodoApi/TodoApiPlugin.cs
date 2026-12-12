using Microsoft.Extensions.DependencyInjection;
using Splicer;

namespace TodoApi;

/// <summary>
/// A plug-in that adds a small to-do API under <c>/todos</c> to the host. The controller is found
/// by MVC like any other; the plug-in only registers the services it uses.
/// </summary>
public sealed class TodoApiPlugin : IPlugin
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
        => services
            .AddSingleton<TodoStore>()
            .AddScoped<RequestStamp>();
}
