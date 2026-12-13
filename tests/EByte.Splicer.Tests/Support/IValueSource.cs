namespace EByte.Splicer.Tests.Support;

/// <summary>A generic host service, registered both closed and as an open generic.</summary>
/// <typeparam name="T">Any type.</typeparam>
internal interface IValueSource<T>
{
    /// <summary>Gets the name that identifies the registration.</summary>
    string Name { get; }
}
