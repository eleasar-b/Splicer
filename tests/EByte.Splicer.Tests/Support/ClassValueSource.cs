namespace EByte.Splicer.Tests.Support;

/// <summary>An open generic <see cref="IValueSource{T}"/> that only fits reference types.</summary>
/// <typeparam name="T">A reference type.</typeparam>
internal sealed class ClassValueSource<T> : IValueSource<T>
    where T : class
{
    /// <inheritdoc />
    public string Name => "class only";
}
