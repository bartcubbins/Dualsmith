// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Effects;

/// <summary>Preview of a charging effect. Time runs from left to right while the battery fills up.</summary>
/// <param name="current">Returns the settings for colour and speed.</param>
/// <param name="usual">Effect to show if charging changes nothing.</param>
public sealed class ChargingStrip(ChargingSettings current, LightingSettings usual, ChargingEffect effect)
    : EffectPicture
{
    // The time span covered by the width of the picture.
    private const double Seconds = 6;

    private double _time;

    public override bool Moves => effect is not (ChargingEffect.None or ChargingEffect.BatteryColor);

    public override void Draw(double passed)
    {
        if (effect == ChargingEffect.None)
        {
            var strip = new LightStrip(usual, usual.Mode);
            strip.Draw(0);
            strip.Pixels.CopyTo(Pixels, 0);

            return;
        }

        // A third of the real speed, which is easier to follow in a picture.
        _time += passed * Math.Clamp(current.Speed, 0.1, 4) / 3;
        var shown = new ChargingSettings
        {
            Effect = effect,
            UseBatteryColor = current.UseBatteryColor || effect == ChargingEffect.BatteryColor,
            Color = current.Color,
        };

        for (var x = 0; x < Width; x++)
        {
            var part = (double)x / Width;
            Set(x, 0, LightEffects.Charging(shown, (int)(part * 100), _time + part * Seconds, out _));
        }

        RepeatFirstRow();
    }
}
