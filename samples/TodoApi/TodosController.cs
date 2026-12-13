using EByte.Splicer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace EByte.Splicer.Samples.TodoApi;

/// <summary>The to-do API: list, get and add items.</summary>
/// <param name="store">The plug-in's item store.</param>
/// <param name="logger">A logger from the host.</param>
[ApiController]
[Route("todos")]
public sealed partial class TodosController(TodoStore store, ILogger<TodosController> logger) : ControllerBase
{
    /// <summary>Gets all items.</summary>
    /// <returns>The items.</returns>
    [HttpGet]
    public IReadOnlyList<TodoItem> GetAll() => store.All();

    /// <summary>Gets an item.</summary>
    /// <param name="id">The item's id.</param>
    /// <returns>The item, or 404.</returns>
    [HttpGet("{id:int}")]
    public ActionResult<TodoItem> Get(int id) => store.Find(id) is { } item ? item : NotFound();

    /// <summary>Adds an item.</summary>
    /// <param name="todo">The new item.</param>
    /// <returns>The created item.</returns>
    [HttpPost]
    public ActionResult<TodoItem> Create(NewTodo todo)
    {
        if (string.IsNullOrWhiteSpace(todo.Title))
        {
            ModelState.AddModelError(nameof(todo.Title), "The title is required.");
            return ValidationProblem();
        }

        var item = store.Add(todo.Title);
        return CreatedAtAction(nameof(Get), new { id = item.Id }, item);
    }

    /// <summary>
    /// Shows where the services come from: <see cref="PluginInfo"/> and <see cref="RequestStamp"/>
    /// from the plug-in's container (the stamp once per request), the logger from the host's.
    /// </summary>
    /// <param name="plugin">The plug-in's info.</param>
    /// <param name="stamp">The request's scoped service.</param>
    /// <returns>The plug-in key and the request number.</returns>
    [HttpGet("about")]
    public object About([FromServices] PluginInfo plugin, [FromServices] RequestStamp stamp)
    {
        LogServed(logger, stamp.Number, plugin.Key);
        return new { plugin = plugin.Key, request = stamp.Number };
    }

    /// <summary>
    /// Absolute routes in all spellings: they still end up below the plug-in's route prefix, such as
    /// <c>api/todoapi/health</c>.
    /// </summary>
    /// <returns>Always "ok".</returns>
    [HttpGet("/health")]
    [HttpGet("~/health-app")]
    [HttpGet("/~/health-root")]
    public ActionResult<string> Health() => Ok("ok");

    [LoggerMessage(Level = LogLevel.Information, Message = "Request {Number} served by plug-in {PluginKey}")]
    private static partial void LogServed(ILogger logger, int number, string pluginKey);
}
