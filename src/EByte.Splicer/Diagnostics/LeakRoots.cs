using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Reflection;
using System.Runtime.Loader;
using EByte.Splicer.Loading;
using EByte.Splicer.Telemetry;

namespace EByte.Splicer.Diagnostics;

/// <summary>Enumerates the objects that are certainly alive and may hold an unloaded plug-in.</summary>
internal static class LeakRoots
{
    private const BindingFlags StaticFields = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>Framework types whose static fields commonly hold plug-in code, and what such a reference means.</summary>
    private static readonly (Type? Type, LeakKind Kind)[] _frameworkTypes =
    [
        (typeof(Timer).Assembly.GetType("System.Threading.TimerQueue"), LeakKind.Timer),
        (typeof(ThreadPool), LeakKind.ThreadPoolWorkItem),
        (typeof(ThreadPool).Assembly.GetType("System.Threading.ThreadPoolWorkQueue+WorkStealingQueueList"), LeakKind.ThreadPoolWorkItem),
        (typeof(AppContext), LeakKind.StaticField),
        (typeof(AssemblyLoadContext), LeakKind.StaticField),
        (typeof(TaskScheduler), LeakKind.StaticField),
        (typeof(Console), LeakKind.StaticField),
        (typeof(ActivitySource), LeakKind.TelemetryListener),
        (typeof(MeterListener), LeakKind.TelemetryListener),
        (typeof(DiagnosticListener), LeakKind.TelemetryListener),
    ];

    /// <summary>
    /// Gets the meters that are not disposed, one root each so the report can name the meter. They
    /// come before everything else: listeners and framework statics also reach them.
    /// </summary>
    /// <returns>One root per meter.</returns>
    public static IEnumerable<GraphRoot> Meters()
    {
        return PluginMeters.Published().Keys.Select(m => new GraphRoot($"Meter '{m.Name}'", LeakKind.Meter, m));
    }

    /// <summary>Gets the static fields of the assemblies that host and plug-ins share.</summary>
    /// <param name="sharedAssemblies">The shared assembly names.</param>
    /// <returns>One root per static field.</returns>
    public static IEnumerable<GraphRoot> SharedStatics(IReadOnlySet<string> sharedAssemblies)
    {
        return AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => sharedAssemblies.Contains(a.GetName().Name ?? "") && AssemblyLoadContext.GetLoadContext(a)?.IsCollectible == false)
            .SelectMany(LoadableTypes)
            .SelectMany(t => Statics(t, LeakKind.StaticField, pluginKey: null));
    }

    /// <summary>Gets well-known framework state: timers, the thread pool, process-wide events.</summary>
    /// <returns>The roots.</returns>
    public static IEnumerable<GraphRoot> Framework()
    {
        yield return new GraphRoot("AssemblyLoadContext.Default", LeakKind.StaticField, AssemblyLoadContext.Default);
        foreach (var (type, leakKind) in _frameworkTypes)
        {
            if (type is null)
            {
                continue;
            }

            foreach (var graphRoot in Statics(type, leakKind, pluginKey: null))
            {
                yield return graphRoot;
            }
        }
    }

    /// <summary>Gets the objects and static fields of a plug-in that is still loaded.</summary>
    /// <param name="loadedPlugin">The live plug-in.</param>
    /// <returns>The roots.</returns>
    public static IEnumerable<GraphRoot> LivePlugin(LoadedPlugin loadedPlugin)
    {
        yield return new GraphRoot($"plug-in '{loadedPlugin.Key}'", LeakKind.OtherPlugin, loadedPlugin.Instance, PluginKey: loadedPlugin.Key);
        yield return new GraphRoot($"services of plug-in '{loadedPlugin.Key}'", LeakKind.OtherPlugin, loadedPlugin.Services, PluginKey: loadedPlugin.Key);
        foreach (var graphRoot in loadedPlugin.Context.Assemblies.SelectMany(LoadableTypes).SelectMany(t => Statics(t, LeakKind.OtherPlugin, loadedPlugin.Key)))
        {
            yield return graphRoot;
        }
    }

    private static IEnumerable<GraphRoot> Statics(Type type, LeakKind leakKind, string? pluginKey)
    {
        if (type.ContainsGenericParameters)
        {
            yield break;
        }

        foreach (var fieldInfo in type.GetFields(StaticFields))
        {
            if (fieldInfo.IsLiteral || fieldInfo.FieldType.IsPointer || fieldInfo.FieldType.IsFunctionPointer || fieldInfo.FieldType.IsPrimitive)
            {
                continue;
            }

            object? value;
            try
            {
                value = fieldInfo.GetValue(null);
            }
            catch (Exception ex) when (ex is NotSupportedException or FieldAccessException or TypeInitializationException or TargetInvocationException)
            {
                continue;
            }

            if (value is not null)
            {
                yield return new GraphRoot($"static field {type.FullName}.{fieldInfo.Name}", leakKind, value, type, fieldInfo.Name, pluginKey);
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
