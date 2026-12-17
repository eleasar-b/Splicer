namespace EByte.Splicer.Services;

/// <summary>The host's services when the host has no container: none.</summary>
internal sealed class EmptyServiceProvider : IServiceProvider
{
    /// <summary>The one instance.</summary>
    public static readonly EmptyServiceProvider Instance = new();

    private EmptyServiceProvider()
    {
    }

    /// <inheritdoc />
    public object? GetService(Type serviceType)
    {
        return null;
    }
}
