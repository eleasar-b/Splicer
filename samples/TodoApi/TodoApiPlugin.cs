using Microsoft.Extensions.DependencyInjection;
using Splicer;
using Splicer.AspNetCore;

namespace TodoApi;

/// <summary>A plug-in that adds a small to-do API under <c>/todos</c> to the host.</summary>
public sealed class TodoApiPlugin : IPlugin
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
        => services
            .AddSingleton<TodoStore>()
            .AddScoped<RequestStamp>()
            .AddSingleton<IEndpointModule, TodoEndpoints>();
}
