// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.Remote;

/// <summary>
/// Stick and trigger positions of every report. Calibration on the phone needs all of them, not only those shown on
/// screen. Written on one thread and sent on another.
/// </summary>
public sealed class StickTrack
{
    // Two axes per stick and two triggers.
    private const int Size = 6;
    // Two seconds, older data is useless.
    private const int Max = 2000 * Size;

    private readonly Lock _lock = new();
    private readonly List<byte> _bytes = [];

    public void Add(InputState s)
    {
        using var hold = _lock.EnterScope();
        if (_bytes.Count >= Max) return;

        _bytes.AddRange(new[] { s.LeftX, s.LeftY, s.RightX, s.RightY, s.L2, s.R2 });
    }

    /// <summary>Samples since the last call.</summary>
    public byte[] Drain()
    {
        using var hold = _lock.EnterScope();
        if (_bytes.Count == 0) return [];

        var taken = _bytes.ToArray();
        _bytes.Clear();
        return taken;
    }

    public static IEnumerable<InputState> Read(byte[] track)
    {
        for (var i = 0; i + Size <= track.Length; i += Size)
        {
            yield return new InputState
            {
                LeftX = track[i],
                LeftY = track[i + 1],
                RightX = track[i + 2],
                RightY = track[i + 3],
                L2 = track[i + 4],
                R2 = track[i + 5],
                ReceivedTicks = Stopwatch.GetTimestamp(),
            };
        }
    }
}
