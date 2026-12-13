namespace EByte.Splicer.Loading;

/// <summary>Decides whether a provided contract assembly can serve a plug-in compiled against another version.</summary>
internal static class ContractVersionPolicy
{
    /// <summary>
    /// The major versions must match (a new major version may break the contract), and the provided
    /// version must be at least the referenced one (the plug-in may use members added later).
    /// </summary>
    /// <param name="providedVersion">The version the exporting plug-in ships.</param>
    /// <param name="referencedVersion">The version the consuming plug-in was compiled against.</param>
    /// <returns>True if the provided version can be used.</returns>
    public static bool IsCompatible(Version providedVersion, Version referencedVersion)
    {
        return providedVersion.Major == referencedVersion.Major && providedVersion >= referencedVersion;
    }
}
