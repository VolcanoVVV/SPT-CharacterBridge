using System;
using System.Diagnostics;

namespace CharacterBridge;

// Measures wall time between consecutive LateUpdates, not GPU time or plugin self-time.
// Keep raw timestamps in ticks until the sample is complete. A suspension discards the window.
internal sealed class IdleSample
{
    internal const int Warmup = 120;
    internal const int Capacity = 600;
    private readonly long[] intervals = new long[Capacity];
    private int count = -Warmup;
    private long previous;

    internal bool Record(long now)
    {
        if (count == Capacity) return false;
        if (count >= 0) intervals[count] = now - previous;
        previous = now;
        return ++count == Capacity;
    }

    internal string Report()
    {
        if (count != Capacity) throw new InvalidOperationException("Incomplete sample");
        Array.Sort(intervals);
        double Milliseconds(long ticks) => ticks * 1000d / Stopwatch.Frequency;
        double Percentile(int p) => Milliseconds(intervals[(Capacity * p + 99) / 100 - 1]);
        long sum = 0;
        foreach (long ticks in intervals) sum += ticks;
        // 1% low is the reciprocal of the mean duration of the slowest six frames.
        const int slow = Capacity / 100;
        long tail = 0;
        for (int i = Capacity - slow; i < Capacity; ++i) tail += intervals[i];
        double low = tail > 0 ? slow * (double)Stopwatch.Frequency / tail : 0;
        return FormattableString.Invariant($"P2 LateUpdate n={Capacity} mean={Milliseconds(sum) / Capacity:F3} ms P50={Percentile(50):F3} P95={Percentile(95):F3} P99={Percentile(99):F3} max={Milliseconds(intervals[^1]):F3} low1={low:F2} fps");
    }
}
