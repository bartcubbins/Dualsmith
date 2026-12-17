// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.Audio;

public interface ISoundSource : IDisposable
{
    /// <summary>Fills the block with 48 kHz stereo. Returns false if there is nothing to play.</summary>
    bool Read(Span<short> block);
}

public interface IVibrationSource
{
    /// <summary>Fills the block with interleaved left and right motor samples. Returns false at the end.</summary>
    bool Read(Span<sbyte> block);
}

/// <summary>A virtual audio device with channels for the motors.</summary>
public interface ISoundCard
{
    bool IsPlaying { get; }

    /// <summary>The device was opened by Windows.</summary>
    event Action? Started;

    /// <summary>Reads the next block of audio and vibration. Returns false if it is not available yet.</summary>
    /// <param name="behind">Number of blocks that will be requested immediately afterwards to catch up.</param>
    bool Read(Span<short> sound, Span<sbyte> motors, int behind = 0);

    /// <summary>Number of audio and microphone underruns.</summary>
    (int Sound, int Microphone) Gaps { get; }
}

/// <summary>Counts dropouts. Longer silence is treated as the end of the sound.</summary>
public sealed class GapCounter
{
    private const double LongestSeconds = 0.5;
    private long _since;
    private volatile int _count;

    public int Count => _count;

    /// <summary>Reports that there is nothing to play.</summary>
    public void Empty() => _since = Stopwatch.GetTimestamp();

    public void Resume()
    {
        if (_since != 0 && Stopwatch.GetElapsedTime(_since).TotalSeconds < LongestSeconds)
        {
            _count++;
        }

        _since = 0;
    }

    /// <summary>Resets the counters after the stream was opened or closed on purpose.</summary>
    public void Clear() => _since = 0;
}

/// <summary>Motor test: left, right, then both with a frequency sweep.</summary>
public sealed class VibrationTest : IVibrationSource
{
    private const double Pulse = 0.4, Pause = 0.3, Sweep = 1.6, Strength = 50, Low = 40, High = 250;
    public const double Seconds = 2 * (Pulse + Pause) + Sweep;

    private int _at;
    private double _turn;

    public bool Read(Span<sbyte> block)
    {
        if (_at >= Seconds * SoundReports.VibrationRate) return false;

        for (var i = 0; i < block.Length; i += 2, _at++)
        {
            var (left, right, frequency) = At((double)_at / SoundReports.VibrationRate);
            _turn += 2 * Math.PI * frequency / SoundReports.VibrationRate;
            var wave = Math.Sin(_turn) * Strength;
            block[i] = (sbyte)(wave * left);
            block[i + 1] = (sbyte)(wave * right);
        }

        return true;
    }

    private static (double Left, double Right, double Frequency) At(double t)
    {
        // Fades of 0.05 seconds prevent clicks.
        static double Soft(double t, double length) =>
            t < 0 || t > length ? 0 : Math.Min(1, Math.Min(t, length - t) / 0.05);

        const double both = 2 * (Pulse + Pause);
        return t < both
            ? (Soft(t, Pulse), Soft(t - Pulse - Pause, Pulse), 80)
            : (Soft(t - both, Sweep), Soft(t - both, Sweep), Low + (High - Low) * (t - both) / Sweep);
    }
}

/// <summary>Plays samples from memory, followed by silence.</summary>
public sealed class SampleSource(short[] samples) : ISoundSource
{
    private int _next;

    public bool Read(Span<short> block)
    {
        var part = samples.AsSpan(_next, Math.Min(block.Length, samples.Length - _next));
        block.Clear();
        part.CopyTo(block);
        _next += part.Length;

        return part.Length > 0;
    }

    public void Dispose() { }
}
