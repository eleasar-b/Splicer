#nullable disable

namespace EByte.Splicer.Tests.Support;

/// <summary>Takes a service with a default value and no nullable annotations, for the service type scan.</summary>
/// <param name="uri">Optional, having a default value.</param>
internal sealed class ScannedObliviousService(Uri uri = null)
{
    /// <summary>Gets the service, so the parameter is used.</summary>
    public Uri Uri => uri;
}
