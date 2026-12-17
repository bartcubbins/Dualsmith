// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;

namespace Dualsmith.Core.Emulation;

/// <summary>Input latency within one second.</summary>
public sealed record DelayStats(double AverageMs, double LongestMs);

/// <summary>
/// Measures the time from receiving a report until the system reads it from the virtual controller. Latency before and
/// after that is not included.
/// </summary>
public sealed class DelayMeter
{
    // Reports may be sent on a different thread than the input thread.
    private readonly Lock _lock = new();
    private long _start;
    private int _count;
    private double _sum, _longest;
    private volatile DelayStats? _last;

    /// <summary>Statistics of the last full second, null at the start.</summary>
    public DelayStats? Last => _last;

    /// <param name="received">Arrival time of the report in <see cref="Stopwatch"/> ticks.</param>
    /// <param name="taken">Time when the system accepted it.</param>
    public void Add(long received, long taken)
    {
        using var hold = _lock.EnterScope();
        if (_start == 0)
        {
            _start = taken;
        }

        var delay = Stopwatch.GetElapsedTime(received, taken).TotalMilliseconds;
        _count++;
        _sum += delay;
        _longest = Math.Max(_longest, delay);

        if (Stopwatch.GetElapsedTime(_start, taken).TotalSeconds < 1) return;

        _last = new DelayStats(_sum / _count, _longest);
        _start = taken;
        _count = 0;
        _sum = _longest = 0;
    }
}
