// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core;

namespace Dualsmith.Pad3D;

/// <summary>Limits the frame rate of the 3D view. Called once per monitor frame.</summary>
public sealed class FrameLimit
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _next;

    /// <param name="max">Maximum frame rate, 0 = limit from the settings.</param>
    public bool IsDue(int max = 0)
    {
        var limit = AppServices.Settings.Settings.PadFps;
        if (max > 0 && (limit <= 0 || limit > max))
        {
            limit = max;
        }

        if (limit <= 0) return true;

        var now = _clock.Elapsed.TotalSeconds;
        // 0.5 ms tolerance, otherwise a limit equal to the monitor's refresh rate would skip frames.
        if (now < _next - 0.0005) return false;

        _next = Math.Max(_next + 1.0 / limit, now);
        return true;
    }
}
