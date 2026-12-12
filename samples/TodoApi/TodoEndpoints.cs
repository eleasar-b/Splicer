using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Splicer;
using Splicer.AspNetCore;

namespace TodoApi;

/// <summary>The to-do API: list, get and add items.</summary>
public sealed partial class TodoEndpoints : IEndpointModule
{
    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var todos = endpoints.MapGroup("/todos").WithTags("Todos");
        todos.MapGet("/", (TodoStore store) => store.All());
        todos.MapGet("/{id:int}", GetById);
        todos.MapPost("/", Create);

        // Shows where the services come from: PluginInfo and RequestStamp from the plug-in's
        // container, ILogger<T> from the host's.
        todos.MapGet("/about", (PluginInfo plugin, RequestStamp stamp, ILogger<TodoEndpoints> logger) =>
        {
            LogServed(logger, stamp.Number, plugin.Id);
            return new { plugin = plugin.Id, request = stamp.Number };
        });
    }

    private static Results<Ok<TodoItem>, NotFound> GetById(int id, TodoStore store)
        => store.Find(id) is { } item ? TypedResults.Ok(item) : TypedResults.NotFound();

    private static Results<Created<TodoItem>, ValidationProblem> Create(NewTodo todo, TodoStore store)
    {
        if (string.IsNullOrWhiteSpace(todo.Title))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["title"] = ["The title is required."] });
        }

        var item = store.Add(todo.Title);
        return TypedResults.Created($"/todos/{item.Id}", item);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Request {Number} served by plug-in {PluginId}")]
    private static partial void LogServed(ILogger logger, int number, string pluginId);
}
