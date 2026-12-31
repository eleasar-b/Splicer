using EByte.Splicer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace EByte.Splicer.Samples.TodoApi;

/// <summary>The to-do API: list, get and add items.</summary>
/// <param name="todoStore">The plug-in's item store.</param>
/// <param name="logger">A logger from the host.</param>
/// <param name="pluginInfo">The plug-in's info, from the plug-in's container.</param>
/// <param name="requestStamp">The request's scoped service, from the plug-in's container.</param>
[ApiController]
[Route("todos")]
public sealed partial class TodosController(TodoStore todoStore, ILogger<TodosController> logger, PluginInfo pluginInfo, RequestStamp requestStamp) : ControllerBase
{
    /// <summary>Gets all items.</summary>
    /// <returns>The items.</returns>
    [HttpGet]
    public IReadOnlyList<TodoItem> GetAll()
    {
        return todoStore.All();
    }

    /// <summary>Gets an item.</summary>
    /// <param name="id">The item's id.</param>
    /// <returns>The item, or 404.</returns>
    [HttpGet("{id:int}")]
    public ActionResult<TodoItem> Get(int id)
    {
        return todoStore.Find(id) is { } todoItem ? todoItem : NotFound();
    }

    /// <summary>Adds an item.</summary>
    /// <param name="newTodo">The new item.</param>
    /// <returns>The created item.</returns>
    [HttpPost]
    public ActionResult<TodoItem> Create(NewTodo newTodo)
    {
        if (string.IsNullOrWhiteSpace(newTodo.Title))
        {
            ModelState.AddModelError(nameof(newTodo.Title), "The title is required.");
            return ValidationProblem();
        }

        var todoItem = todoStore.Add(newTodo.Title);
        return CreatedAtAction(nameof(Get), new { id = todoItem.Id }, todoItem);
    }

    /// <summary>
    /// Shows where the services come from: <see cref="PluginInfo"/> and <see cref="RequestStamp"/>
    /// from the plug-in's container (the stamp once per request), the logger from the host's.
    /// </summary>
    /// <returns>The plug-in key and the request number.</returns>
    [HttpGet("about")]
    public object About()
    {
        LogServed(logger, requestStamp.Number, pluginInfo.Key);
        return new { plugin = pluginInfo.Key, request = requestStamp.Number };
    }

    /// <summary>
    /// Absolute routes in all spellings: they still end up below the plug-in's route prefix, such as
    /// <c>api/todoapi/health</c>.
    /// </summary>
    /// <returns>Always "ok".</returns>
    [HttpGet("/health")]
    [HttpGet("~/health-app")]
    [HttpGet("/~/health-root")]
    public ActionResult<string> Health()
    {
        return Ok("ok");
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Request {Number} served by plug-in {PluginKey}")]
    private static partial void LogServed(ILogger logger, int number, string pluginKey);
}
