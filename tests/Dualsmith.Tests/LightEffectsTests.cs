// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Settings;
using Xunit;

namespace Dualsmith.Tests;

public class LightEffectsTests
{
    private static readonly InputState Idle = new() { LeftX = 128, LeftY = 128, BatteryPercent = 55, AccelY = 8192 };

    [Fact]
    public void OnlyAnimatedEffectsChange()
    {
        foreach (var mode in Enum.GetValues<LightMode>())
        {
            var l = new LightingSettings { Mode = mode };
            var seen = Enumerable.Range(0, 1200)
                .Select(i => LightEffects.Color(l, Idle, i / 60.0, i / 60.0))
                .Distinct()
                .Count();
            Assert.True(LightEffects.UsesSpeed(mode) ? seen > 1 : seen == 1, $"{mode}: {seen}");
        }

        foreach (var mode in Enum.GetValues<PlayerLedMode>())
        {
            var l = new LightingSettings { PlayerLedMode = mode };
            var seen = Enumerable.Range(0, 1200)
                .Select(i => LightEffects.PlayerLeds(l, Idle, i / 60.0))
                .Distinct()
                .ToArray();
            Assert.True(LightEffects.IsAnimated(mode) ? seen.Length > 1 : seen.Length == 1, $"{mode}: {seen.Length}");
            Assert.All(seen, x => Assert.InRange(x, 0, 31));
        }
    }

    [Theory]
    [InlineData(LightMode.Police)]
    [InlineData(LightMode.Storm)]
    [InlineData(LightMode.Heartbeat)]
    public void FlashesAreLimited(LightMode mode)
    {
        var l = new LightingSettings { Mode = mode, Speed = 4 };
        Assert.NotEqual(0, AssertCalm(Enumerable.Range(0, 7200).Select(i =>
        {
            var (r, g, b) = LightEffects.Color(l, Idle, i / 60.0, 1);
            return (i / 60.0, (double)Math.Max(r, Math.Max(g, b)));
        })));
    }

    [Fact]
    public void ReactsToTheController()
    {
        var l = new LightingSettings { Mode = LightMode.Buttons, Color = new(10, 0, 0), Color2 = new(0, 0, 200) };
        Assert.Equal((0, 0, 200), LightEffects.Color(l, Idle, 5, 0));
        Assert.Equal((10, 0, 0), LightEffects.Color(l, Idle, 5, double.MaxValue));

        l.Mode = LightMode.Triggers;
        Assert.Equal((10, 0, 0), LightEffects.Color(l, Idle, 5, 1));
        Assert.Equal((0, 0, 200), LightEffects.Color(l, new InputState { R2 = 255 }, 5, 1));

        l.Mode = LightMode.Stick;
        Assert.Equal((10, 0, 0), LightEffects.Color(l, new InputState { LeftX = 121, LeftY = 133 }, 5, 1));
        Assert.NotEqual((10, 0, 0), LightEffects.Color(l, new InputState { LeftX = 255, LeftY = 128 }, 5, 1));

        l.PlayerLedMode = PlayerLedMode.Triggers;
        Assert.Equal(0b00100, LightEffects.PlayerLeds(l, Idle, 0));
        Assert.Equal(0b01111, LightEffects.PlayerLeds(l, new InputState { L2 = 255, R2 = 100 }, 0));
    }

    [Fact]
    public void PlayerLightsFollowLightbar()
    {
        var l = new LightingSettings { PlayerLedMode = PlayerLedMode.Light };

        byte Lit(LightMode mode, InputState s, bool paired = false, double t = 0, double sincePress = 9)
        {
            l.Mode = mode;
            return LightEffects.PlayerLeds(l, s, t, paired, default, sincePress);
        }

        Assert.Equal((0b11111, 0), (Lit(LightMode.Static, Idle), Lit(LightMode.Off, Idle)));
        Assert.Equal((0b00100, 0b11111), (Lit(LightMode.Breathing, Idle), Lit(LightMode.Breathing, Idle, t: 1.5)));
        Assert.Equal((0b00011, 0b11000), (Lit(LightMode.Police, Idle), Lit(LightMode.Police, Idle, t: 0.6)));
        Assert.Equal((0b00100, 0b10001), (Lit(LightMode.Police, Idle, true), Lit(LightMode.Police, Idle, true, 0.6)));
        Assert.Equal(
            (0b00100, 0b11111), (Lit(LightMode.Buttons, Idle), Lit(LightMode.Buttons, Idle, sincePress: 0)));

        // The right side is lower.
        var right = new InputState { LeftX = 255, AccelX = -8192 };
        Assert.Equal((0b10000, 0b10000), (Lit(LightMode.Stick, right), Lit(LightMode.Tilt, right)));
        Assert.Equal((0b10001, 0b10001), (Lit(LightMode.Stick, right, true), Lit(LightMode.Tilt, right, true)));
        Assert.Equal((0b00100, 0b00100), (Lit(LightMode.Stick, Idle), Lit(LightMode.Tilt, Idle)));
    }

    [Fact]
    public void PlayerLightsMoveWithAnimatedEffects()
    {
        foreach (var mode in Enum.GetValues<LightMode>())
        {
            var l = new LightingSettings { Mode = mode, PlayerLedMode = PlayerLedMode.Light };
            foreach (var paired in new[] { false, true })
            {
                var seen = Enumerable.Range(0, 1200)
                    .Select(i => LightEffects.PlayerLeds(l, Idle, i / 60.0, paired))
                    .Distinct()
                    .ToArray();
                Assert.True(LightEffects.UsesSpeed(mode) && mode != LightMode.Buttons
                    ? seen.Length > 1
                    : seen.Length == 1, $"{mode}: {seen.Length}");
                Assert.All(seen, x => Assert.True(x < 32 && (!paired || x == LightEffects.Mirror(x)), $"{mode}: {x}"));
            }
        }
    }

    // Generates 48 kHz stereo audio from a function of time and feeds it in blocks. Returns the levels after every
    // block.
    private static List<(double T, MusicLevels Now)> Listen(double seconds, Func<double, double> wave)
    {
        const int block = 512;
        var music = new MusicAnalyzer();
        var samples = new short[block * 2];
        var seen = new List<(double, MusicLevels)>();

        for (var n = 0; n < seconds * 48000; n += block)
        {
            for (var i = 0; i < block; i++)
            {
                samples[i * 2] = samples[i * 2 + 1] = (short)(32000 * wave((n + i) / 48000.0));
            }

            music.Feed(samples);
            seen.Add(((n + block) / 48000.0, music.Now));
        }

        return seen;
    }

    // Short low-frequency hits.
    private static double Drum(double t, double perSecond) =>
        Math.Exp(-(t % (1 / perSecond)) * 25) * Math.Sin(2 * Math.PI * 70 * t);

    private static int Beats(List<(double T, MusicLevels Now)> seen) =>
        seen.Zip(seen.Skip(1)).Count(p => p.Second.Now.Beat > p.First.Now.Beat);

    [Theory]
    [InlineData(1)]
    [InlineData(0.05)]
    public void FindsBeatsInLoudAndQuietMusic(double volume)
    {
        Assert.InRange(Beats(Listen(10, t => volume * Drum(t, 2))), 19, 21);
        // A long low note.
        Assert.InRange(Beats(Listen(10, t => volume * Math.Sin(2 * Math.PI * 60 * t))), 0, 1);
    }

    [Fact]
    public void MusicColorFollowsTheTone()
    {
        var l = new LightingSettings { Mode = LightMode.MusicTone };

        (byte R, byte G, byte B) At(double frequency) =>
            LightEffects.Color(l, Idle, 0, 1, Listen(3, t => 0.5 * Math.Sin(2 * Math.PI * frequency * t))[^1].Now);

        var bass = At(60);
        var treble = At(9000);
        Assert.True(bass.R > 200 && bass.B < bass.R, $"{bass}");
        Assert.True(treble.B > 200 && treble.R < treble.B, $"{treble}");
    }

    [Theory]
    [InlineData(80, 0b00001, 0b00100)]
    [InlineData(250, 0b00010, 0b00100)]
    [InlineData(800, 0b00100, 0b01010)]
    [InlineData(2500, 0b01000, 0b10001)]
    [InlineData(8000, 0b10000, 0b10001)]
    public void EqualizerBands(double frequency, byte leds, byte inPairs)
    {
        var l = new LightingSettings { PlayerLedMode = PlayerLedMode.Equalizer };
        var now = Listen(3, t => 0.5 * Math.Sin(2 * Math.PI * frequency * t))[^1].Now;
        Assert.Equal(
            (leds, inPairs),
            (LightEffects.PlayerLeds(l, Idle, 0, false, now), LightEffects.PlayerLeds(l, Idle, 0, true, now)));
        Assert.Equal(0, Listen(6, t => t < 3 ? Math.Sin(2 * Math.PI * frequency * t) : 0)[^1].Now.Bands);
    }

    // Drums, hi-hats, bass and melody, compressed like most music.
    private static double Song(double t)
    {
        static double Tone(double f, double t) => Math.Sin(2 * Math.PI * f * t);
        static double Hit(double t, double every, double fall) => Math.Exp(-(t % every) * fall);

        double[] bass = [55, 55, 82, 65], tune = [440, 523, 659, 784, 880, 659, 523, 587];
        var note = tune[(int)(t / 0.375) % 8];
        var lead = Tone(note, t) + 0.5 * Tone(2 * note, t) + 0.35 * Tone(3 * note, t) + 0.2 * Tone(5 * note, t);
        var sound = 0.9 * Hit(t, 0.5, 18) * Tone(65, t)
            + 0.5 * Hit(t + 0.5, 1, 14) * Tone(220, t)
            + 0.3 * Hit(t + 0.125, 0.25, 30) * Tone(8300, t)
            + 0.4 * Tone(bass[(int)(t / 2) % 4], t)
            + 0.15 * (Tone(262, t) + Tone(330, t) + Tone(392, t))
            + 0.25 * Hit(t, 0.375, 5) * lead;

        return 0.8 * Math.Tanh(3 * sound);
    }

    [Fact]
    public void EqualizerIsStableInDenseMusic()
    {
        const double from = 4, to = 20;
        var seen = Listen(to, Song).Where(x => x.T > from).Select(x => x.Now.Bands).ToList();

        for (var i = 0; i < 5; i++)
        {
            var light = seen.Select(b => (b >> i & 1) != 0).ToList();
            Assert.InRange(light.Count(on => on) / (double)light.Count, 0.05, 0.6);
            Assert.InRange(light.Zip(light.Skip(1)).Count(p => p.Second && !p.First) / (to - from), 0.5, 3);
        }
    }

    /// <summary>Modern music is loud all the time, but the lights still have to react to it.</summary>
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(false, 0.05)]
    [InlineData(true, 0.05)]
    public void LevelFollowsDenseMusic(bool paired, double volume)
    {
        const double from = 4, to = 20;
        var l = new LightingSettings { PlayerLedMode = PlayerLedMode.Music };
        var seen = Listen(to, t => volume * Song(t))
            .Where(x => x.T > from)
            .Select(x => LightEffects.PlayerLeds(l, Idle, 0, paired, x.Now))
            .ToList();
        var shares = seen.GroupBy(b => b).ToDictionary(g => g.Key, g => g.Count() / (double)seen.Count);
        var text = string.Join(", ", shares.OrderBy(p => p.Key).Select(p => $"{p.Key:b5} {p.Value:0%}"));

        byte[] steps = paired ? [0b00100, 0b01110, 0b11111] : [0b00001, 0b00011, 0b00111, 0b01111, 0b11111];
        Assert.All(steps, b => Assert.True(shares.GetValueOrDefault(b) is > 0.05 and < 0.6, text));
        // The centre LED is never the only one that is off.
        Assert.True(shares.Keys.All(b => b == 0 || steps.Contains(b)), text);
        // Counts how often the level starts to rise. This track has eight notes per second, more would be flickering.
        var changes = seen.Where((b, i) => i == 0 || b != seen[i - 1]).ToList();
        var hits = changes.Where((b, i) => i > 1 && b > changes[i - 1] && changes[i - 1] < changes[i - 2]).Count();
        Assert.InRange(hits / (to - from), 1, 8);
    }

    [Fact]
    public void EqualizerColorFollowsSpectrum()
    {
        // Drum, voice and cymbal in turn, two per second.
        var l = new LightingSettings { Mode = LightMode.MusicLevel };
        double[] notes = [80, 800, 8000];
        var seen = Listen(
            12,
            t =>
                0.5 * Math.Exp(-(t % 0.5) * 6) * Math.Sin(2 * Math.PI * notes[(int)(t / 0.5) % 3] * t)).Where(x =>
                    x.T > 3)
            .Select(x => LightEffects.Color(l, Idle, 0, 1, x.Now)).ToList();
        Assert.Contains(seen, c => c.R > 2 * c.G && c.R > 2 * c.B);
        Assert.Contains(seen, c => c.G > 2 * c.R && c.G > 2 * c.B);
        Assert.Contains(seen, c => c.B > 2 * c.G && c.B > c.R);
    }

    [Fact]
    public void MusicLightIsOffInSilence()
    {
        var end = Listen(6, t => t < 3 ? Drum(t, 2) : 0)[^1].Now;
        Assert.True(end is { Level: < 0.01, Peak: < 0.01, Beat: < 0.01 }, $"{end}");
        Assert.Equal(
            0,
            LightEffects.PlayerLeds(new LightingSettings { PlayerLedMode = PlayerLedMode.Music }, Idle, 0, false, end));
        Assert.Equal(
            31,
            LightEffects.PlayerLeds(
                new LightingSettings { PlayerLedMode = PlayerLedMode.Music },
                Idle,
                0,
                false,
                new MusicLevels { Peak = 1 }));
    }

    [Theory]
    [InlineData(LightMode.MusicBeat, 2)]
    [InlineData(LightMode.MusicBeat, 5)]
    [InlineData(LightMode.MusicBeat, 9)]
    [InlineData(LightMode.MusicTone, 5)]
    [InlineData(LightMode.MusicTone, 9)]
    [InlineData(LightMode.MusicLevel, 5)]
    [InlineData(LightMode.MusicLevel, 9)]
    public void MusicFlashesAreLimited(LightMode mode, double perSecond)
    {
        var l = new LightingSettings { Mode = mode, Color = new(255, 0, 0), Color2 = new(255, 255, 255) };
        AssertCalm(Listen(20, t => Drum(t, perSecond)).Select(x =>
        {
            var (r, g, b) = LightEffects.Color(l, Idle, x.T, 1, x.Now);
            return (x.T, (double)Math.Max(r, Math.Max(g, b)));
        }));
    }

    /// <summary>Returns the number of flashes.</summary>
    internal static int AssertCalm(IEnumerable<(double T, double Light)> light)
    {
        var flashes = new List<double>();
        double low = 255, previous = 255;
        var rising = false;

        foreach (var (t, now) in light)
        {
            if (now < previous)
            {
                low = now;
                rising = false;
            }
            else if (!rising && now - low > 50)
            {
                flashes.Add(t);
                rising = true;
            }

            previous = now;
        }

        for (var i = 3; i < flashes.Count; i++)
        {
            Assert.True(flashes[i] - flashes[i - 3] > 0.95, $"4 flashes from {flashes[i - 3]:0.00} s");
        }

        return flashes.Count;
    }

    [Fact]
    public void DropsFillToChargeLevel()
    {
        Assert.Equal(0b10000, LightEffects.Drops(0, 3, out _));
        Assert.Equal(0b00001, LightEffects.Drops(4, 3, out _));
        Assert.Equal(0b10001, LightEffects.Drops(5, 3, out _));
        Assert.Equal(0b00111, LightEffects.Drops(12, 3, out var landed));
        Assert.Equal(3, landed);
    }
}
