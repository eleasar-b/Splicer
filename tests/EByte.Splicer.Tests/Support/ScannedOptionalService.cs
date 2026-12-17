using System.Text;

namespace EByte.Splicer.Tests.Support;

/// <summary>
/// Takes only nullable services, so the compiler marks the constructor instead of each parameter,
/// for the service type scan.
/// </summary>
/// <param name="stringBuilder">Optional.</param>
/// <param name="httpClient">Optional.</param>
internal sealed class ScannedOptionalService(StringBuilder? stringBuilder, HttpClient? httpClient)
{
    /// <summary>Gets the services, so the parameters are used.</summary>
    public object?[] Services => [stringBuilder, httpClient];
}
