namespace EByte.Splicer.AspNetCore.Caches;

/// <summary>Recognizes types that come from plug-ins, i.e. from collectible assemblies.</summary>
internal static class CollectibleTypes
{
    /// <summary>Checks whether a type is, contains or is built on a type from a collectible assembly.</summary>
    /// <param name="type">The type.</param>
    /// <returns>True if the type would keep a collectible assembly in memory.</returns>
    public static bool Involves(Type type)
    {
        return type.Assembly.IsCollectible
               || (type.HasElementType && Involves(type.GetElementType()!))
               || (type.IsConstructedGenericType && type.GenericTypeArguments.Any(Involves));
    }
}
