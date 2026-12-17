// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.Effects;

/// <summary>Blinks all lights to identify a controller. Overrides everything else.</summary>
public sealed class IdentifyLayer : IOutputLayer
{
    public const double Seconds = 2, BlinkSeconds = 0.4;
    // Stopwatch ticks, 0 = never.
    private long _started;

    public int Priority => 30;

    public void Start() => _started = Stopwatch.GetTimestamp();

    public void Apply(DualSenseDevice device, OutputState o, double timeSeconds)
    {
        if (_started != 0)
        {
            Blink(o, Stopwatch.GetElapsedTime(_started).TotalSeconds);
        }
    }

    public static void Blink(OutputState o, double passed)
    {
        if (passed >= Seconds) return;

        var on = passed % BlinkSeconds < BlinkSeconds / 2;
        o.LightR = o.LightG = o.LightB = (byte)(on ? 255 : 0);
        o.PlayerLeds = (byte)(on ? 0b11111 : 0);
        o.PlayerLedsInstant = true;
        o.PlayerLedBrightness = LedBrightness.High;
    }
}
