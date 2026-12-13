using System.Collections;
using System.Reflection;

namespace EByte.Splicer.AspNetCore.Caches;

/// <summary>Removes plug-in types from caches that are dictionaries keyed by <see cref="Type"/>.</summary>
internal static class TypeKeyedCaches
{
    /// <summary>Checks whether a field type is a generic dictionary keyed by <see cref="Type"/>.</summary>
    /// <param name="fieldType">The field's type.</param>
    /// <returns>True for e.g. <c>ConcurrentDictionary&lt;Type, T&gt;</c>.</returns>
    public static bool IsKeyedByType(Type fieldType)
    {
        return fieldType.IsConstructedGenericType && fieldType.GenericTypeArguments[0] == typeof(Type);
    }

    /// <summary>Removes plug-in types from every type-keyed dictionary in the instance fields of an object.</summary>
    /// <param name="owner">The object that holds the caches.</param>
    public static void RemoveCollectibleKeysFromFields(object owner)
    {
        for (var type = owner.GetType(); type is not null; type = type.BaseType)
        {
            foreach (var fieldInfo in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (IsKeyedByType(fieldInfo.FieldType) && fieldInfo.GetValue(owner) is IDictionary cacheDictionary)
                {
                    RemoveCollectibleKeys(cacheDictionary);
                }
            }
        }
    }

    /// <summary>Removes the entries whose key involves a type from a collectible assembly.</summary>
    /// <param name="cacheDictionary">The cache; concurrent dictionaries can be changed while they are enumerated.</param>
    public static void RemoveCollectibleKeys(IDictionary cacheDictionary)
    {
        foreach (var keyType in cacheDictionary.Keys.Cast<Type>().Where(CollectibleTypes.Involves).ToList())
        {
            cacheDictionary.Remove(keyType);
        }
    }
}
