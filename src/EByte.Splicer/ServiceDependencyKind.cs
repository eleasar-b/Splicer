namespace EByte.Splicer;

/// <summary>How a plug-in's constructor asks for a service, read from the parameter's type.</summary>
public enum ServiceDependencyKind
{
    /// <summary>A plain parameter such as <c>IBlobStore blobStore</c>: the class cannot be made without it.</summary>
    Required,

    /// <summary>
    /// A nullable parameter such as <c>ITextExtractor? textExtractor</c>, or one with a default value:
    /// the class works without the service.
    /// </summary>
    Optional,

    /// <summary>An <see cref="IEnumerable{T}"/> parameter: the class takes every registered service, also none.</summary>
    Many,
}
