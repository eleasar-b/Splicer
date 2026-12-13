namespace EByte.Splicer.Tests.Support;

/// <summary>The implementation of <see cref="IValueSource{T}"/>.</summary>
/// <typeparam name="T">Any type.</typeparam>
internal sealed class ValueSource<T> : IValueSource<T>
{
    /// <inheritdoc />
    public string Name { get; init; } = "open generic";
}
