using System.Diagnostics.Metrics;

namespace EByte.Splicer.Samples.LeakyMeter;

/// <summary>A static meter with an observable counter whose callback is plug-in code, the way EF Core has one.</summary>
internal static class LeakyMetrics
{
    /// <summary>The meter's name.</summary>
    public const string MeterName = "EByte.Splicer.Samples.LeakyMeter";

    private static long _count;

    /// <summary>Gets the meter, which is never disposed.</summary>
    public static Meter Meter { get; } = CreateMeter();

    /// <summary>Counts one call.</summary>
    public static void Increment()
    {
        Interlocked.Increment(ref _count);
    }

    private static Meter CreateMeter()
    {
        var meter = new Meter(MeterName);
        meter.CreateObservableCounter("leaky.count", () => Interlocked.Read(ref _count));
        return meter;
    }
}
