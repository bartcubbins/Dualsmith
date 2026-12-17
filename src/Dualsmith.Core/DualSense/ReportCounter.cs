// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;

namespace Dualsmith.Core.DualSense;

/// <summary>Counts reports and calculates connection statistics once a second.</summary>
/// <param name="history">Receives every gap.</param>
internal sealed class ReportCounter(bool isBluetooth, LinkHistory history)
{
    // A good link has gaps of up to 27 ms a few times per second. A bad link rarely loses reports, it delays them and
    // delivers them in bursts, thirty times per second or more.
    private const double LongPauseMs = 20;

    // Averaged, so that a single dropout does not make the indicator jump.
    private const int SecondsJudged = 5;

    // The sequence number has 4 bits over Bluetooth and 8 bits over USB.
    private readonly int _numberMask = isBluetooth ? 0x0F : 0xFF;
    private long _total, _crcErrors, _dropped;
    private long _last;
    private int? _lastNumber;

    // Start of the current second.
    private long _start = Stopwatch.GetTimestamp();
    private int _count;
    private double _shortest = double.MaxValue, _longest, _sum, _waited;
    private long _lostBefore;

    private readonly Queue<(double Ms, double Waited, int Came, long Lost)> _seconds = new();

    /// <summary>Ignores the next jump in the sequence numbers.</summary>
    public void Skip() => _lastNumber = null;

    /// <summary>Returns the statistics once per second, otherwise null.</summary>
    public ReportStats? Add(InputState state)
    {
        var now = state.ReceivedTicks;
        double interval = 0;
        if (_last != 0)
        {
            interval = Stopwatch.GetElapsedTime(_last, now).TotalMilliseconds;
            _shortest = Math.Min(_shortest, interval);
            _longest = Math.Max(_longest, interval);
            _sum += interval;
            _waited += Math.Max(0, interval - LongPauseMs);
        }

        _last = now;
        _count++;
        _total++;

        if (!state.CrcOk)
        {
            _crcErrors++;
            // The sequence number may be corrupted as well.
            _lastNumber = (_lastNumber + 1) & _numberMask;
        }
        else if (state.IsFullReport)
        {
            if (_lastNumber is { } before)
            {
                _dropped += (state.SeqNo - before - 1) & _numberMask;
            }

            _lastNumber = state.SeqNo;
        }

        history.Add(now, interval, _dropped + _crcErrors);

        var seconds = Stopwatch.GetElapsedTime(_start, now).TotalSeconds;
        if (seconds < 1) return null;

        var lost = _dropped + _crcErrors - _lostBefore;
        _lostBefore += lost;

        var stats = new ReportStats
        {
            RateHz = _count / seconds,
            IntervalAvgMs = _count > 1 ? _sum / (_count - 1) : 0,
            IntervalMinMs = _shortest == double.MaxValue ? 0 : _shortest,
            IntervalMaxMs = _longest,
            TotalReports = _total,
            CrcErrors = _crcErrors,
            DroppedSeq = _dropped,
            Link = isBluetooth ? GetQuality(seconds, lost) : LinkQuality.None
        };
        _start = now;
        _count = 0;
        _shortest = double.MaxValue;
        _longest = 0;
        _sum = 0;
        _waited = 0;

        return stats;
    }

    // Judges the last seconds by the share of time without reports and the number of lost reports.
    private LinkQuality GetQuality(double seconds, long lost)
    {
        _seconds.Enqueue((seconds * 1000, _waited, _count, lost));
        if (_seconds.Count > SecondsJudged)
        {
            _seconds.Dequeue();
        }

        var waited = _seconds.Sum(s => s.Waited) / _seconds.Sum(s => s.Ms);
        var missing = _seconds.Sum(s => s.Lost) / (double)_seconds.Sum(s => s.Came + s.Lost);

        return (waited, missing) switch
        {
            (<= 0.03, <= 0.005) => LinkQuality.Strong,
            (<= 0.06, <= 0.02) => LinkQuality.Good,
            (<= 0.15, <= 0.05) => LinkQuality.Fair,
            _ => LinkQuality.Weak
        };
    }
}
