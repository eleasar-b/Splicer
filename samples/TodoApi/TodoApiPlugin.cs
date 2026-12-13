using EByte.Splicer;
using EByte.Splicer.AspNetCore;
using Microsoft.Extensions.DependencyInjection;

[assembly: SplicerPlugin("a498f8b3-21fa-40b1-9a72-0ad519269204", "TodoApi", DisplayName = "To-do list")]
[assembly: SplicerWebPlugin(FrontendEntry = "index.js", Icon = "icon.svg")]

namespace EByte.Splicer.Samples.TodoApi;

/// <summary>
/// A plug-in that adds a small to-do API under <c>/api/todoapi/todos</c> to the host, and a frontend
/// in <c>wwwroot</c>. The controller is found by MVC like any other; the plug-in only registers the
/// services it uses.
/// </summary>
public sealed class TodoApiPlugin : IPlugin
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
    {
        services
            .AddSingleton<TodoStore>()
            .AddScoped<RequestStamp>();
    }
}
