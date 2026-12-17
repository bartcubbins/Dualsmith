// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;

namespace Dualsmith.Core.DualSense;

/// <summary>Report statistics of a short interval.</summary>
/// <param name="LongestMs">Longest gap between reports.</param>
/// <param name="Lost">Reports that were lost or corrupted.</param>
public readonly record struct LinkPoint(double LongestMs, long Lost);

/// <summary>
/// Connection history of the last ten minutes in steps of 250 ms. Written on the input thread, aggregated into chart
/// points by the reader.
/// </summary>
public sealed class LinkHistory
{
    public const int PartMs = 250, SecondsKept = 600;

    // Ring buffer.
    private readonly LinkPoint[] _parts = new LinkPoint[SecondsKept * 1000 / PartMs];
    private readonly Lock _lock = new();
    // Total number of points written.
    private long _count;

    // Current part.
    private long _start;
    private double _longest;
    private long _lostBefore;

    /// <summary>Records an input report.</summary>
    /// <param name="pauseMs">Time since the previous report.</param>
    /// <param name="lost">Total since the controller was connected.</param>
    internal void Add(long now, double pauseMs, long lost)
    {
        if (_start == 0)
        {
            _start = now;
        }

        _longest = Math.Max(_longest, pauseMs);
        var parts = (long)(Stopwatch.GetElapsedTime(_start, now).TotalMilliseconds / PartMs);
        if (parts == 0) return;

        lock (_lock)
        {
            // There are no updates while the controller is silent, so one gap may span several parts.
            for (var left = Math.Min(parts, _parts.Length); left > 0; left--)
            {
                _parts[_count++ % _parts.Length] = new(_longest, left == 1 ? lost - _lostBefore : 0);
            }
        }

        _start += parts * PartMs * Stopwatch.Frequency / 1000;
        _longest = 0;
        _lostBefore = lost;
    }

    /// <summary>Entries after the ones the phone already has.</summary>
    /// <param name="known">Number of parts already sent.</param>
    /// <param name="count">Total number of parts.</param>
    public LinkPoint[] After(long known, out long count)
    {
        lock (_lock)
        {
            count = _count;
            var parts = new LinkPoint[Math.Min(_count - known, _parts.Length)];
            for (var i = 0; i < parts.Length; i++)
            {
                parts[i] = _parts[(_count - parts.Length + i) % _parts.Length];
            }

            return parts;
        }
    }

    /// <summary>Appends entries received from the PC.</summary>
    public void Add(IEnumerable<LinkPoint> parts)
    {
        lock (_lock)
        {
            foreach (var part in parts)
            {
                _parts[_count++ % _parts.Length] = part;
            }
        }
    }

    /// <summary>Number of points so far. The chart only needs to redraw when it changes.</summary>
    public long GetCount(int pointMs)
    {
        lock (_lock)
        {
            return _count * PartMs / pointMs;
        }
    }

    /// <summary>Newest point last. Incomplete points are left out so that drawn ones never change.</summary>
    /// <param name="pointMs">A multiple of <see cref="PartMs"/>.</param>
    /// <param name="seconds">Duration in seconds.</param>
    public LinkPoint[] Read(int pointMs, int seconds)
    {
        var size = pointMs / PartMs;
        lock (_lock)
        {
            var end = _count / size;
            var oldest = (Math.Max(0, _count - _parts.Length) + size - 1) / size;
            var start = Math.Max(oldest, end - seconds * 1000L / pointMs);
            var points = new LinkPoint[Math.Max(0, end - start)];

            for (var i = 0; i < points.Length * size; i++)
            {
                var part = _parts[(start * size + i) % _parts.Length];
                var point = points[i / size];
                points[i / size] = new(Math.Max(point.LongestMs, part.LongestMs), point.Lost + part.Lost);
            }

            return points;
        }
    }
}
