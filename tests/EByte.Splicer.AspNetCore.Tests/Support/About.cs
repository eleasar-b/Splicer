namespace EByte.Splicer.AspNetCore.Tests.Support;

/// <summary>The answer of the TodoApi plug-in's <c>/todos/about</c> endpoint.</summary>
/// <param name="Plugin">The plug-in key.</param>
/// <param name="Request">The number of the request's scoped service.</param>
internal sealed record About(string Plugin, int Request);
