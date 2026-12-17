namespace EByte.Splicer.Metadata;

/// <summary>The type of a constructor parameter, as far as service dependencies care.</summary>
/// <param name="Type">The service type: the parameter's type, or the element type of an <see cref="IEnumerable{T}"/>.</param>
/// <param name="IsEnumerable">True if the parameter is an <see cref="IEnumerable{T}"/>.</param>
internal sealed record ParameterShape(TypeIdentity Type, bool IsEnumerable);
