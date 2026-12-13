using System.Reflection;
using System.Runtime.Loader;
using EByte.Splicer.Loading;

namespace EByte.Splicer.Diagnostics;

/// <summary>Enumerates the objects that are certainly alive and may hold an unloaded plug-in.</summary>
internal static class LeakRoots
{
    private const BindingFlags StaticFields = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>Framework types whose static fields commonly hold plug-in code, and what such a reference means.</summary>
    private static readonly (Type? Type, LeakKind Kind)[] s_frameworkTypes =
    [
        (typeof(Timer).Assembly.GetType("System.Threading.TimerQueue"), LeakKind.Timer),
        (typeof(ThreadPool), LeakKind.ThreadPoolWorkItem),
        (typeof(ThreadPool).Assembly.GetType("System.Threading.ThreadPoolWorkQueue+WorkStealingQueueList"), LeakKind.ThreadPoolWorkItem),
        (typeof(AppContext), LeakKind.StaticField),
        (typeof(AssemblyLoadContext), LeakKind.StaticField),
        (typeof(TaskScheduler), LeakKind.StaticField),
        (typeof(Console), LeakKind.StaticField),
    ];

    /// <summary>Gets the static fields of the assemblies that host and plug-ins share.</summary>
    /// <param name="sharedAssemblies">The shared assembly names.</param>
    /// <returns>One root per static field.</returns>
    public static IEnumerable<GraphRoot> SharedStatics(IReadOnlySet<string> sharedAssemblies)
        => AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => sharedAssemblies.Contains(a.GetName().Name ?? "") && AssemblyLoadContext.GetLoadContext(a)?.IsCollectible == false)
            .SelectMany(LoadableTypes)
            .SelectMany(t => Statics(t, LeakKind.StaticField, pluginKey: null));

    /// <summary>Gets well-known framework state: timers, the thread pool, process-wide events.</summary>
    /// <returns>The roots.</returns>
    public static IEnumerable<GraphRoot> Framework()
    {
        yield return new GraphRoot("AssemblyLoadContext.Default", LeakKind.StaticField, AssemblyLoadContext.Default);
        foreach (var (type, kind) in s_frameworkTypes)
        {
            if (type is null)
            {
                continue;
            }

            foreach (var root in Statics(type, kind, pluginKey: null))
            {
                yield return root;
            }
        }
    }

    /// <summary>Gets the objects and static fields of a plug-in that is still loaded.</summary>
    /// <param name="plugin">The live plug-in.</param>
    /// <returns>The roots.</returns>
    public static IEnumerable<GraphRoot> LivePlugin(LoadedPlugin plugin)
    {
        yield return new GraphRoot($"plug-in '{plugin.Key}'", LeakKind.OtherPlugin, plugin.Instance, PluginKey: plugin.Key);
        yield return new GraphRoot($"services of plug-in '{plugin.Key}'", LeakKind.OtherPlugin, plugin.Services, PluginKey: plugin.Key);
        foreach (var root in plugin.Context.Assemblies.SelectMany(LoadableTypes).SelectMany(t => Statics(t, LeakKind.OtherPlugin, plugin.Key)))
        {
            yield return root;
        }
    }

    private static IEnumerable<GraphRoot> Statics(Type type, LeakKind kind, string? pluginKey)
    {
        if (type.ContainsGenericParameters)
        {
            yield break;
        }

        foreach (var field in type.GetFields(StaticFields))
        {
            if (field.IsLiteral || field.FieldType.IsPointer || field.FieldType.IsFunctionPointer || field.FieldType.IsPrimitive)
            {
                continue;
            }

            object? value;
            try
            {
                value = field.GetValue(null);
            }
            catch (Exception ex) when (ex is NotSupportedException or FieldAccessException or TypeInitializationException or TargetInvocationException)
            {
                continue;
            }

            if (value is not null)
            {
                yield return new GraphRoot($"static field {type.FullName}.{field.Name}", kind, value, type, field.Name, pluginKey);
            }
        }
    }

    private static IEnumerable<Type> LoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.OfType<Type>();
        }
    }
}
