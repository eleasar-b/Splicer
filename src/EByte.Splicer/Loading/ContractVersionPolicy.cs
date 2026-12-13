namespace EByte.Splicer.Loading;

/// <summary>Decides whether a provided contract assembly can serve a plug-in compiled against another version.</summary>
internal static class ContractVersionPolicy
{
    /// <summary>
    /// The major versions must match (a new major version may break the contract), and the provided
    /// version must be at least the referenced one (the plug-in may use members added later).
    /// </summary>
    /// <param name="provided">The version the exporting plug-in ships.</param>
    /// <param name="referenced">The version the consuming plug-in was compiled against.</param>
    /// <returns>True if the provided version can be used.</returns>
    public static bool IsCompatible(Version provided, Version referenced)
        => provided.Major == referenced.Major && provided >= referenced;
}
