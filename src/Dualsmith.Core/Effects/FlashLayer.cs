// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.Effects;

/// <summary>Shows a short light signal on top of the lighting and the game.</summary>
public sealed class FlashLayer : IOutputLayer
{
    private sealed record Flash(byte R, byte G, byte B, byte Leds, long Until);

    private volatile Flash? _flash;

    public int Priority => 25;

    public void Show((byte R, byte G, byte B) color, byte leds, double seconds = 2.5) =>
        _flash = new(color.R, color.G, color.B, leds, Stopwatch.GetTimestamp() + (long)(seconds * Stopwatch.Frequency));

    public void Apply(DualSenseDevice device, OutputState o, double timeSeconds)
    {
        if (_flash is not { } f) return;

        if (Stopwatch.GetTimestamp() >= f.Until)
        {
            _flash = null;
            return;
        }

        o.LightR = f.R;
        o.LightG = f.G;
        o.LightB = f.B;
        o.PlayerLeds = f.Leds;
        o.PlayerLedsInstant = true;
        o.PlayerLedBrightness = LedBrightness.High;
    }
}
