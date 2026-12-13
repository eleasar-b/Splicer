namespace EByte.Splicer.Samples.TodoApi;

/// <summary>The request body for a new to-do item.</summary>
/// <param name="Title">What to do.</param>
public sealed record NewTodo(string Title);
