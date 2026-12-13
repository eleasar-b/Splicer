namespace EByte.Splicer.Samples.TodoApi;

/// <summary>A to-do item.</summary>
/// <param name="Id">The item's id.</param>
/// <param name="Title">What to do.</param>
/// <param name="Done">Whether it is done.</param>
public sealed record TodoItem(int Id, string Title, bool Done);
