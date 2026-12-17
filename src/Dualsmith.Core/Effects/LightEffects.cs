// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Effects;

/// <summary>
/// Colours and player LED patterns of the effects. All functions are pure. Hues range from 0 to 1: 0 red, 1/3 green,
/// 2/3 blue. Player LEDs are bits, the lowest one is on the left.
/// </summary>
public static class LightEffects
{
    // Accelerometer units per g.
    private const double RawPerG = 8192;

    /// <summary>Which settings an effect uses. The page hides the others.</summary>
    public static bool UsesColor(LightMode m) =>
        m is LightMode.Static or LightMode.Breathing
            || UsesSecondColor(m)
            || m is LightMode.Heartbeat or LightMode.Stick;

    public static bool UsesSecondColor(LightMode m) =>
        m is LightMode.TwoColors or LightMode.Buttons or LightMode.Triggers or LightMode.MusicBeat;

    public static bool UsesSpeed(LightMode m) =>
        m is not (LightMode.Static or LightMode.BatteryLevel or LightMode.Off or LightMode.Triggers
                or LightMode.Tilt or LightMode.Stick or LightMode.Screen)
            && !IsMusic(m);

    private static bool IsMusic(LightMode m) => m is LightMode.MusicBeat or LightMode.MusicTone or LightMode.MusicLevel;

    public static bool UsesMusic(LightingSettings l, ChargingSettings? charging = null) =>
        IsMusic(l.Mode) || GetPlayerLeds(l, charging).Mode is PlayerLedMode.Music or PlayerLedMode.Equalizer;

    public static bool UsesScreen(LightMode m) => m == LightMode.Screen;

    public static bool IsAnimated(PlayerLedMode m) =>
        m is PlayerLedMode.Running or PlayerLedMode.FromCenter or PlayerLedMode.FillUp or PlayerLedMode.Sparkle;

    /// <summary>The player LEDs follow another effect and have no speed setting.</summary>
    public static bool IsFollowing(PlayerLedMode m) =>
        m is PlayerLedMode.Triggers or PlayerLedMode.Music or PlayerLedMode.Equalizer or PlayerLedMode.Light;

    /// <summary>Mode and speed of the player LEDs, with separate settings for charging.</summary>
    /// <param name="charging">Null if the controller is not charging.</param>
    public static (PlayerLedMode Mode, double Speed) GetPlayerLeds(LightingSettings l, ChargingSettings? charging) =>
        charging is { PlayerLeds: not (PlayerLedMode.Usual or PlayerLedMode.Light) }
            ? (charging.PlayerLeds, charging.PlayerLedSpeed)
            : (l.PlayerLedMode, l.PlayerLedSpeed);

    /// <param name="sincePress">Seconds since a button was released, 0 while one is held.</param>
    /// <param name="screen">Current colour of the screen.</param>
    public static (byte R, byte G, byte B) Color(
        LightingSettings l,
        InputState s,
        double t,
        double sincePress,
        MusicLevels music = default,
        (byte R, byte G, byte B) screen = default)
    {
        var br = Math.Clamp(l.Brightness, 0, 1);
        // 0 would stop the animation or divide by zero.
        var sp = Math.Max(0.1, l.Speed);
        var one = (l.Color.R, l.Color.G, l.Color.B);
        var two = (l.Color2.R, l.Color2.G, l.Color2.B);

        switch (l.Mode)
        {
            case LightMode.Off: return (0, 0, 0);
            case LightMode.Breathing: return Scale(one, br * Breath(t, sp));
            // Full cycle in 10 seconds.
            case LightMode.Rainbow: return Scale(Hsv(t * 0.1 * sp % 1.0), br);
            case LightMode.BatteryLevel: return Scale(BatteryColor(s.BatteryPercent), br);
            case LightMode.TwoColors: return Scale(Mix(one, two, GetWave(t, sp)), br);
            case LightMode.Heartbeat: return Scale(one, br * Heartbeat(t, Calm(sp)));

            // These three vary hue and brightness independently.
            case LightMode.Fire:
                return Scale(Hsv(0.015 + 0.075 * Noise(t * 5 * sp, 1)), br * (0.4 + 0.6 * Noise(t * 7 * sp, 2)));
            case LightMode.Aurora:
                return Scale(Hsv(0.30 + 0.50 * Noise(t * 0.35 * sp, 3)), br * (0.45 + 0.55 * Noise(t * 0.6 * sp, 4)));
            case LightMode.Ocean:
                return Scale(Hsv(0.48 + 0.17 * Noise(t * 0.5 * sp, 5)), br * (0.35 + 0.65 * Breath(t, sp * 0.6)));
            case LightMode.Police:
                return Siren(t, sp) switch
                {
                    < 0 => Scale((255, 0, 0), br),
                    > 0 => Scale((0, 0, 255), br),
                    _ => ((byte)0, (byte)0, (byte)0)
                };

            case LightMode.Storm: return Scale(Mix((10, 20, 90), (225, 235, 255), Lightning(t, Calm(sp))), br);
            case LightMode.Buttons: return Scale(Mix(one, two, Press(sincePress, sp)), br);
            case LightMode.Triggers: return Scale(Mix(one, two, Math.Max(s.L2, s.R2) / 255.0), br);
            case LightMode.Tilt:
            {
                // Yaw and pitch change the hue. Blue when lying flat.
                var side = Math.Clamp(s.AccelX / RawPerG, -1, 1);
                var forward = Math.Clamp(s.AccelZ / RawPerG, -1, 1);
                var hue = 0.6 + 0.35 * side + 0.35 * forward;

                return Scale(Hsv((hue % 1.0 + 1) % 1.0), br);
            }

            case LightMode.Stick:
            {
                double x = (s.LeftX - 127.5) / 127.5, y = (s.LeftY - 127.5) / 127.5;
                var hue = (Math.Atan2(y, x) / (2 * Math.PI) + 1) % 1.0;
                // Ignore the usual drift.
                return Scale(Mix(one, Hsv(hue), Math.Clamp((Math.Sqrt(x * x + y * y) - 0.12) / 0.6, 0, 1)), br);
            }

            case LightMode.MusicBeat:
                return Scale(Mix(one, two, music.Beat), br * (0.15 + 0.35 * music.Level + 0.5 * music.Beat));
            case LightMode.MusicTone: return Scale(Tone(music), br * (0.15 + 0.85 * music.Level));
            // Red for bass to violet for treble.
            case LightMode.MusicLevel: return Scale(Hsv(0.8 * music.Leader), br * (0.15 + 0.85 * music.Level));
            case LightMode.Screen: return Scale(screen, br);
            default: return Scale(one, br);
        }
    }

    /// <param name="paired">The LEDs are wired in pairs, so the pattern must be symmetric.</param>
    /// <param name="sincePress">See <see cref="Color"/>, also for the screen colour.</param>
    /// <param name="charging">See <see cref="GetPlayerLeds"/>.</param>
    public static byte PlayerLeds(
        LightingSettings l,
        InputState s,
        double t,
        bool paired = false,
        MusicLevels music = default,
        double sincePress = double.MaxValue,
        (byte R, byte G, byte B) screen = default,
        ChargingSettings? charging = null)
    {
        var (mode, speed) = GetPlayerLeds(l, charging);
        var sp = Math.Max(0.1, speed);
        switch (mode)
        {
            case PlayerLedMode.Player: return OutputReportBuilder.PlayerPattern(l.PlayerNumber);
            case PlayerLedMode.Custom: return paired ? Mirror(l.CustomPlayerLeds) : l.CustomPlayerLeds;
            case PlayerLedMode.BatteryLevel: return LevelLeds(s.BatteryPercent, paired);
            case PlayerLedMode.Running: return Running(t * 6 * sp, paired);
            case PlayerLedMode.FromCenter:
                return ((int)(t * 4 * sp) % 4) switch { 0 => 0b00100, 1 => 0b01010, 2 => 0b10001, _ => 0 };
            case PlayerLedMode.FillUp:
                return paired ? GetCenterLeds((int)(t * 4 * sp) % 4) : (byte)((1 << (int)(t * 4 * sp) % 6) - 1);
            case PlayerLedMode.Sparkle: return Sparkle(t * 3 * sp, paired);
            case PlayerLedMode.Triggers: return Triggers(s, paired);
            // In mirrored mode the lights grow from the centre. The battery patterns would turn the centre off in
            // between.
            case PlayerLedMode.Music:
                return paired ? GetCenterLeds(Steps(music.Peak, 3)) : Level(Steps(music.Peak, 5), false);
            case PlayerLedMode.Equalizer: return Equalizer(music, paired);
            case PlayerLedMode.Light: return FollowLight(l, s, t, paired, music, sincePress, screen);
            default: return 0;
        }
    }

    // Applies the rhythm of the lightbar effect to the five white LEDs: breathing, heartbeat and flashing.
    private static byte FollowLight(
        LightingSettings l,
        InputState s,
        double t,
        bool paired,
        MusicLevels music,
        double sincePress,
        (byte R, byte G, byte B) screen)
    {
        var sp = Math.Max(0.1, l.Speed);
        switch (l.Mode)
        {
            case LightMode.Off: return 0;
            case LightMode.BatteryLevel: return LevelLeds(s.BatteryPercent, paired);
            case LightMode.Breathing: return GetCenterShare(Breath(t, sp));
            case LightMode.Heartbeat: return GetCenterShare(Heartbeat(t, Calm(sp)));
            case LightMode.Ocean: return GetCenterShare(Breath(t, sp * 0.6));
            case LightMode.Aurora: return GetCenterShare(Noise(t * 0.6 * sp, 4));
            case LightMode.Storm: return GetCenterShare(Lightning(t, Calm(sp)));
            case LightMode.Fire: return Sparkle(t * 3 * sp, paired);
            // All colours in four sweeps.
            case LightMode.Rainbow: return Running(t * 3.2 * sp, paired);
            // One colour in the centre, the other one at the edges.
            case LightMode.TwoColors:
                return Mirror((byte)(0b00100 >> (int)Math.Round(2 * GetWave(t, sp))));
            // One colour per half, or centre and edges in mirrored mode.
            case LightMode.Police:
                return Siren(t, sp) switch
                {
                    < 0 => (byte)(paired ? 0b00100 : 0b00011),
                    > 0 => (byte)(paired ? 0b10001 : 0b11000),
                    _ => 0
                };
            case LightMode.Buttons: return GetCenterLeds(1 + Steps(Press(sincePress, sp), 2));
            case LightMode.Triggers: return Triggers(s, paired);
            case LightMode.Stick: return PositionToLeds((s.LeftX - 127.5) / 127.5, paired);
            // Moves to the lower side like a ball.
            case LightMode.Tilt: return PositionToLeds(-s.AccelX / RawPerG, paired);
            case LightMode.MusicBeat: return GetCenterShare(music.Beat);
            case LightMode.MusicTone: return music.Level > 0.02
                ? PositionToLeds(2 * music.Leader - 1, paired)
                : (byte)0;
            case LightMode.MusicLevel: return Equalizer(music, paired);
            case LightMode.Screen: return GetCenterShare(Math.Max(screen.R, Math.Max(screen.G, screen.B)) / 255.0);
            default: return 0b11111;
        }
    }

    private static byte Sparkle(double step, bool paired)
    {
        byte leds = 0;
        for (var i = 0; i < (paired ? 3 : 5); i++)
        {
            if (Hash((int)(step + i * 0.2), 10 + i) > 0.6)
            {
                leds |= (byte)(1 << i);
            }
        }

        return paired ? Mirror(leds) : leds;
    }

    // The centre LED is always on, a light press adds the next ones and a strong press the outer ones.
    private static byte Triggers(InputState s, bool paired)
    {
        const int touched = 20, strong = 180;
        var leds = 0b00100;
        leds |= s.L2 > touched ? 0b00010 : 0;
        leds |= s.L2 > strong ? 0b00001 : 0;
        leds |= s.R2 > touched ? 0b01000 : 0;
        leds |= s.R2 > strong ? 0b10000 : 0;

        return paired ? Mirror((byte)leds) : (byte)leds;
    }

    // In paired mode there are three bars: bass in the centre, treble at the edges.
    private static byte Equalizer(MusicLevels music, bool paired)
    {
        if (!paired) return music.Bands;

        var bass = (music.Bands & 0b00011) != 0 ? 0b00100 : 0;
        var middle = (music.Bands & 0b00100) != 0 ? 0b01010 : 0;
        var treble = (music.Bands & 0b11000) != 0 ? 0b10001 : 0;

        return (byte)(bass | middle | treble);
    }

    // A single LED at a position from -1 (left) to 1, or both LEDs at that distance from the centre.
    private static byte PositionToLeds(double place, bool paired)
    {
        var light = (byte)(1 << (int)Math.Round(2 + 2 * Math.Clamp(place, -1, 1)));
        return paired ? Mirror(light) : light;
    }

    // A bar for a value of 0..1 that grows from the centre.
    private static byte GetCenterShare(double share) => GetCenterLeds(Steps(share, 3));

    // Red for bass, green for mids, blue for treble. Most of the common part is removed, otherwise the result would
    // always be white.
    private static (byte R, byte G, byte B) Tone(MusicLevels m)
    {
        // White during silence.
        const double rest = 0.02;
        var common = 0.8 * Math.Min(m.Bass, Math.Min(m.Middle, m.Treble));
        double r = m.Bass - common + rest, g = m.Middle - common + rest, b = m.Treble - common + rest;
        var max = Math.Max(r, Math.Max(g, b));

        return ((byte)(255 * r / max), (byte)(255 * g / max), (byte)(255 * b / max));
    }

    /// <param name="leds">The player LEDs follow the effect up to the battery level.</param>
    public static (byte R, byte G, byte B) Charging(
        ChargingSettings c, int pct, double t, out byte leds, bool paired = false)
    {
        var baseCol = c.UseBatteryColor ? BatteryColor(pct) : (c.Color.R, c.Color.G, c.Color.B);
        var br = Math.Clamp(c.Brightness, 0, 1);
        var sp = Math.Max(0.1, c.Speed);
        var target = Math.Clamp((int)Math.Ceiling(pct / 20.0), 1, 5);
        leds = Level(target, paired);

        switch (c.Effect)
        {
            case ChargingEffect.Breathing:
            {
                var breath = Breath(t, sp);
                leds = FillTo(breath, target, paired);
                return Scale(baseCol, br * breath);
            }

            case ChargingEffect.Pulse:
            {
                var beat = Heartbeat(t, sp);
                leds = FillTo(beat, target, paired);
                return Scale(baseCol, br * beat);
            }

            case ChargingEffect.Rainbow:
                leds = Running(t * 6 * sp, paired);
                return Scale(Hsv(t * 0.15 * sp % 1.0), br);

            case ChargingEffect.Wave:
            {
                leds = Running(t * 6 * sp, paired);
                var hueBase = c.UseBatteryColor ? pct / 100.0 * 0.33 : 0.08;
                var hue = (hueBase + 0.05 * Math.Sin(t * 2 * sp) + 1) % 1.0;

                return Scale(Hsv(hue), br * (0.6 + 0.4 * Breath(t, sp * 2)));
            }

            case ChargingEffect.FillUp:
            {
                var count = Math.Min(target, (int)(t * 3 * sp % (target + 2)) + 1);
                leds = Level(count, paired);
                return Scale(baseCol, br * (0.25 + 0.75 * count / 5.0));
            }

            case ChargingEffect.Drops:
                leds = Drops((int)(t * 7 * sp), target, out var landed, paired);
                return Scale(baseCol, br * (0.25 + 0.75 * landed / target));

            case ChargingEffect.Lightning:
            {
                var flash = Lightning(t, Calm(sp));
                leds = flash > 0.3 ? (byte)0b11111 : leds;
                return Scale(Mix(Scale(baseCol, 0.45), (255, 255, 255), flash), br);
            }

            default: return Scale(baseCol, br);
        }
    }

    // A bar for a value of 0..1 up to the battery level. In paired mode it grows from the centre.
    private static byte FillTo(double share, int target, bool paired) => paired
        ? GetCenterLeds(Steps(share, (int)Math.Ceiling(target * 3 / 5.0)))
        : Level(Steps(share, target), false);

    /// <summary>LEDs drop in from the right and pile up on the left until they show the charge level.</summary>
    public static byte Drops(int step, int target, out int landed, bool paired = false)
    {
        // Steps for holding the final level.
        const int hold = 6;
        if (paired)
        {
            // Fill from the edges to the centre, then show the level.
            step %= 3 + hold;
            landed = step < 3 ? 0 : target;
            return step < 3 ? Mirror((byte)(1 << step)) : Level(target, true);
        }

        // Each LED moves one step less than the previous one.
        var length = hold;
        for (var k = 0; k < target; k++)
        {
            length += 5 - k;
        }

        step %= length;
        for (landed = 0; landed < target; landed++)
        {
            var way = 5 - landed;
            if (step < way) return (byte)((1 << landed) - 1 | 1 << (4 - step));
            step -= way;
        }

        return (byte)((1 << target) - 1);
    }

    // A light running back and forth, or from the centre to the edges and back.
    private static byte Running(double step, bool paired)
    {
        if (paired) return ((int)step % 4) switch { 0 => 0b00100, 2 => 0b10001, _ => 0b01010 };

        const int count = 5;
        var k = (int)step % (2 * count - 2);
        return (byte)(1 << (k < count ? k : 2 * count - 2 - k));
    }

    // Slows down high speeds so that flashing effects never exceed three flashes a second.
    private static double Calm(double speed) => speed <= 1 ? speed : Math.Min(1.5, 1 + (speed - 1) / 6);

    // 0..1 and back within 5 seconds.
    private static double GetWave(double t, double speed) => 0.5 - 0.5 * Math.Cos(2 * Math.PI * t * speed / 5);

    // 1 while a button is pressed, then fades out within 0.6 seconds.
    private static double Press(double since, double speed) => Math.Clamp(1 - since * speed / 0.6, 0, 1);

    // -1 red, 1 blue, 0 for the short gaps in between.
    private static int Siren(double t, double speed) =>
        (t * Calm(speed) % 1.0) switch { < 0.4 => -1, >= 0.5 and < 0.9 => 1, _ => 0 };

    // One breath takes 3 seconds. Never fully off, because that would look like a fault.
    private static double Breath(double t, double speed) =>
        0.08 + 0.92 * (0.5 - 0.5 * Math.Cos(2 * Math.PI * t * speed / 3.0));

    // Two beats and a pause, 1.4 seconds in total.
    private static double Heartbeat(double t, double speed)
    {
        var ph = t * speed % 1.4;
        var k = ph < 0.12 ? ph / 0.12                   // up
            : ph < 0.3 ? 1 - (ph - 0.12) / 0.18 * 0.7   // most of the way down
            : ph < 0.42 ? 0.3 + (ph - 0.3) / 0.12 * 0.7 // up again
            : ph < 0.8 ? 1 - (ph - 0.42) / 0.38         // slowly out
            : 0;
        return Math.Max(0.05, k);
    }

    // A double flash at a random moment of every period.
    private static double Lightning(double t, double speed)
    {
        var period = 3 / speed;
        var n = (int)(t / period);
        // Seconds since the first flash.
        var x = t - n * period - Hash(n, 7) * (period - 1.4);

        return x < 0 ? 0
            : x < 0.2 ? Math.Exp(-x * 18) // short
            : Math.Exp(-(x - 0.2) * 7);   // the second flash fades more slowly
    }

    // Smooth noise 0..1.
    private static double Noise(double x, int seed)
    {
        var i = (int)Math.Floor(x);
        var f = x - i;
        f = f * f * (3 - 2 * f);

        return Hash(i, seed) * (1 - f) + Hash(i + 1, seed) * f;
    }

    // Deterministic pseudo-random number 0..1. The factors are large primes.
    private static double Hash(int i, int seed)
    {
        unchecked
        {
            var h = (uint)i * 374761393u + (uint)seed * 668265263u;
            h = (h ^ h >> 13) * 1274126177u;
            return ((h ^ h >> 16) & 0xFFFF) / 65535.0;
        }
    }

    public static byte LevelLeds(int pct, bool paired = false) =>
        Level(Math.Clamp((int)Math.Ceiling(pct / 20.0), 0, 5), paired);

    // Turns on the given number of LEDs, from the left or around the centre in paired mode.
    private static byte Level(int count, bool paired)
    {
        if (!paired) return (byte)((1 << count) - 1);
        return count switch { 0 => 0, 1 => 0b00100, 2 => 0b01010, 3 => 0b01110, 4 => 0b11011, _ => 0b11111 };
    }

    // The number of filled steps for a value of 0..1. Very small values count as zero.
    private static int Steps(double share, int max) => Math.Clamp((int)Math.Ceiling((share - 0.01) * max), 0, max);

    private static byte GetCenterLeds(int step) => step switch { 0 => 0, 1 => 0b00100, 2 => 0b01110, _ => 0b11111 };

    /// <summary>Mirrors the lit half.</summary>
    public static byte Mirror(byte leds) =>
        (byte)(leds | (leds & 1) << 4 | (leds & 2) << 2 | (leds & 8) >> 2 | (leds & 16) >> 4);

    public static (byte R, byte G, byte B) BatteryColor(int pct)
    {
        // red (0) -> yellow (0.5) -> green (1). Green is limited to 200, because the green LED is brighter than the red
        // one.
        var p = Math.Clamp(pct, 0, 100) / 100.0;
        return p < 0.5
            ? ((byte)255, (byte)(p * 2 * 200), (byte)0)
            : ((byte)(255 * (1 - (p - 0.5) * 2)), (byte)200, (byte)0);
    }

    /// <summary>Converts a hue of 0..1 at full saturation. Between two corners only one channel changes.</summary>
    internal static (byte R, byte G, byte B) Hsv(double h)
    {
        var i = (int)(h * 6);
        var f = h * 6 - i;
        byte q = (byte)(255 * (1 - f)), tt = (byte)(255 * f), m = 255, z = 0;

        return (i % 6) switch
        {
            0 => (m, tt, z),
            1 => (q, m, z),
            2 => (z, m, tt),
            3 => (z, q, m),
            4 => (tt, z, m),
            _ => (m, z, q),
        };
    }

    internal static (byte R, byte G, byte B) Mix((byte R, byte G, byte B) a, (byte R, byte G, byte B) b, double k) =>
        ((byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k));

    private static (byte R, byte G, byte B) Scale((byte R, byte G, byte B) c, double k)
    {
        k = Math.Clamp(k, 0, 1);
        return ((byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k));
    }
}
