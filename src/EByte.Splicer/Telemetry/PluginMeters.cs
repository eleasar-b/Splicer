using System.Diagnostics.Metrics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace EByte.Splicer.Telemetry;

/// <summary>
/// Finds the <see cref="Meter"/>s that belong to a plug-in. The runtime keeps every meter in a
/// process-wide list until it is disposed, so a meter with an observable instrument whose callback
/// is plug-in code keeps the plug-in in memory (EF Core does this). .NET has no public API for an
/// instrument's callback, so this is the only place in Splicer that reads it from a private field.
/// If the field cannot be read, no meter is considered the plug-in's.
/// </summary>
internal static class PluginMeters
{
    private const string CallbackFieldName = "_callback";

    /// <summary>
    /// Gets a value indicating whether this .NET version stores an observable instrument's callback
    /// where Splicer looks for it. If not, <see cref="FindOwnedBy"/> finds nothing.
    /// </summary>
    public static bool CanReadCallbacks
    {
        get
        {
            return CallbackField(typeof(ObservableCounter<long>)) is not null
                   && CallbackField(typeof(ObservableUpDownCounter<long>)) is not null
                   && CallbackField(typeof(ObservableGauge<long>)) is not null;
        }
    }

    /// <summary>Lists the meters that are not disposed and have at least one instrument.</summary>
    /// <returns>The meters with their instruments.</returns>
    public static Dictionary<Meter, List<Instrument>> Published()
    {
        var meters = new Dictionary<Meter, List<Instrument>>(ReferenceEqualityComparer.Instance);

        // Start() reports every existing instrument right away; measurements are never enabled.
        using var meterListener = new MeterListener();
        meterListener.InstrumentPublished = (instrument, _) =>
        {
            if (!meters.TryGetValue(instrument.Meter, out var instruments))
            {
                meters[instrument.Meter] = instruments = [];
            }

            instruments.Add(instrument);
        };
        meterListener.Start();
        return meters;
    }

    /// <summary>
    /// Finds the meters that belong to a plug-in: at least one instrument's callback is plug-in code
    /// and no callback is code of the host or another plug-in. A meter with an instrument whose
    /// callback cannot be read is left out.
    /// </summary>
    /// <param name="assemblyLoadContext">The plug-in's load context.</param>
    /// <returns>The plug-in's meters.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static List<Meter> FindOwnedBy(AssemblyLoadContext assemblyLoadContext)
    {
        if (!CanReadCallbacks)
        {
            return [];
        }

        return Published()
            .Where(m => IsOwnedBy(m.Value, assemblyLoadContext))
            .Select(m => m.Key)
            .ToList();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool IsOwnedBy(List<Instrument> instruments, AssemblyLoadContext assemblyLoadContext)
    {
        var owned = false;
        foreach (var instrument in instruments.Where(i => i.IsObservable))
        {
            if (CallbackField(instrument.GetType())?.GetValue(instrument) is not Delegate callback)
            {
                return false;
            }

            foreach (var handler in callback.GetInvocationList())
            {
                var declaringAssembly = handler.Method.DeclaringType?.Assembly;
                if (declaringAssembly is null || !ReferenceEquals(AssemblyLoadContext.GetLoadContext(declaringAssembly), assemblyLoadContext))
                {
                    return false;
                }

                owned = true;
            }
        }

        return owned;
    }

    private static FieldInfo? CallbackField(Type instrumentType)
    {
        for (var type = instrumentType; type is not null && type != typeof(Instrument); type = type.BaseType)
        {
            if (type.GetField(CallbackFieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) is { } fieldInfo)
            {
                return fieldInfo;
            }
        }

        return null;
    }
}
