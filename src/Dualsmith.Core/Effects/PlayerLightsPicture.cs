// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Effects;

/// <summary>Preview of the player LEDs with simulated battery, input, music and screen.</summary>
/// <param name="current">Returns the settings for speed, custom LEDs and lightbar mode.</param>
/// <param name="player">Player number, only used by that mode.</param>
/// <param name="paired">See <see cref="LightEffects.PlayerLeds"/>.</param>
/// <param name="charging">Set for charging modes.</param>
public sealed class PlayerLightsPicture(
    LightingSettings current,
    PlayerLedMode mode,
    int player,
    bool paired,
    ChargingSettings? charging = null) : EffectPicture
{
    private const int Percent = 60;
    private const int Distance = 40;
    private const double HalfWidth = 14, HalfHeight = 9, Corner = 7;

    private static readonly (byte, byte, byte) On = (235, 239, 255), Off = (52, 56, 72);

    // Every effect is lit at this time.
    private double _time = 0.5;

    // Without a charging effect there is nothing to follow, so the normal LEDs are used.
    private bool FollowsCharging => mode == PlayerLedMode.Light
        && charging is { Enabled: true, Effect: not ChargingEffect.None };

    private bool IsUsual => mode == PlayerLedMode.Usual
        || (mode == PlayerLedMode.Light && charging != null && !FollowsCharging);

    private PlayerLedMode Shown => IsUsual ? current.PlayerLedMode : mode;

    public override bool Moves => FollowsCharging ? charging!.Effect != ChargingEffect.BatteryColor
        : Shown == PlayerLedMode.Light
            ? current.Mode is not (LightMode.Static or LightMode.BatteryLevel or LightMode.Off)
            : LightEffects.IsAnimated(Shown) || LightEffects.IsFollowing(Shown);

    public override void Draw(double passed)
    {
        _time += passed;
        var leds = GetMask();

        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var light = Math.Clamp((int)Math.Round((x - Width / 2.0) / Distance), -2, 2);
                var color = (leds >> (light + 2) & 1) != 0 ? On : Off;
                Set(x, y,
                    LightEffects.Mix(Dark, color, DrawShade(x - Width / 2.0 - light * Distance, y - Height / 2.0)));
            }
        }
    }

    private byte GetMask()
    {
        if (FollowsCharging)
        {
            LightEffects.Charging(charging!, Percent, _time, out var leds, paired);
            return leds;
        }

        var shown = new LightingSettings
        {
            Mode = current.Mode,
            Speed = current.Speed,
            PlayerLedMode = Shown,
            PlayerNumber = IsUsual ? current.PlayerNumber : Math.Max(1, player),
            CustomPlayerLeds = current.CustomPlayerLeds,
            PlayerLedSpeed = charging == null || IsUsual ? current.PlayerLedSpeed : charging.PlayerLedSpeed,
        };
        // Slow sweep in both directions.
        var up = 0.5 - 0.5 * Math.Cos(2 * _time);
        var press = (byte)(255 * up);
        var pad = new InputState
        {
            L2 = press,
            R2 = press,
            LeftX = press,
            AccelX = (short)(8192 * (1 - 2 * up)),
            BatteryPercent = Percent
        };

        var bands = 0;
        for (var i = 0; i < 5; i++)
        {
            bands |= Math.Sin(_time * (3 + 1.3 * i) + i * 1.7) > 0 ? 1 << i : 0;
        }

        // Two beats per second with alternating strength.
        var hit = (_time % 1 < 0.5 ? 1 : 0.7) * Math.Exp(-_time % 0.5 * 4);

        return LightEffects.PlayerLeds(
            shown,
            pad,
            _time,
            paired,
            new MusicLevels(up, hit, hit, 0, 0, 0, (byte)bands, up),
            // One press every 1.5 seconds.
            _time % 1.5,
            (press, press, press));
    }

    // Pixel coverage, for smooth edges.
    private static double DrawShade(double x, double y)
    {
        var dx = Math.Max(0, Math.Abs(x) - (HalfWidth - Corner));
        var dy = Math.Max(0, Math.Abs(y) - (HalfHeight - Corner));

        return Math.Clamp((Corner - Math.Sqrt(dx * dx + dy * dy)) / 2 + 0.5, 0, 1);
    }
}
