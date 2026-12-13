using System.Collections.Concurrent;

namespace EByte.Splicer.Samples.TodoApi;

/// <summary>Keeps the to-do items in memory, for as long as the plug-in is loaded.</summary>
public sealed class TodoStore
{
    private readonly ConcurrentDictionary<int, TodoItem> _items = new();
    private int _nextId;

    /// <summary>Gets all items, ordered by id.</summary>
    /// <returns>The items.</returns>
    public IReadOnlyList<TodoItem> All()
    {
        return _items.Values.OrderBy(i => i.Id).ToList();
    }

    /// <summary>Gets an item.</summary>
    /// <param name="id">The item's id.</param>
    /// <returns>The item, or null if there is none with this id.</returns>
    public TodoItem? Find(int id)
    {
        return _items.GetValueOrDefault(id);
    }

    /// <summary>Adds a new item.</summary>
    /// <param name="title">What to do.</param>
    /// <returns>The new item.</returns>
    public TodoItem Add(string title)
    {
        var todoItem = new TodoItem(Interlocked.Increment(ref _nextId), title, Done: false);
        _items[todoItem.Id] = todoItem;
        return todoItem;
    }
}
