// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Effects;
using Dualsmith.Core.Settings;
using Xunit;

namespace Dualsmith.Tests;

public class ScreenColorsTests
{
    // GPU textures have padded rows.
    private const int W = 40, H = 22, Stride = W * 4 + 32;

    private static byte[] Picture(Func<int, int, (int R, int G, int B)> at)
    {
        var picture = new byte[Stride * (H - 1) + W * 4];
        for (var i = 0; i < W * H; i++)
        {
            var (r, g, b) = at(i % W, i / W);
            var p = i / W * Stride + i % W * 4;
            picture[p] = (byte)b;
            picture[p + 1] = (byte)g;
            picture[p + 2] = (byte)r;
        }

        return picture;
    }

    private static (byte R, byte G, byte B) Seen(Func<int, int, (int R, int G, int B)> at)
    {
        var colors = new ScreenColors();
        colors.Analyze(Picture(at), W, H, Stride);
        colors.Move(10);

        return colors.Now;
    }

    [Fact]
    public void FindsMainColor()
    {
        var forest = Seen((_, _) => (40, 120, 50));
        Assert.True(forest.G > 2 * forest.R && forest.G > 2 * forest.B, $"{forest}");
        // A grey room with a red lamp should result in a reddish colour.
        var lamp = Seen((x, _) => x < 6 ? (255, 20, 10) : (70, 70, 70));
        Assert.True(lamp.R > 1.5 * lamp.G && lamp.R > 1.5 * lamp.B, $"{lamp}");
        Assert.Equal((255, 255, 255), Seen((_, _) => (255, 255, 255)));
    }

    [Fact]
    public void FollowsBrightness()
    {
        Assert.Equal((0, 0, 0), Seen((_, _) => (3, 3, 3)));

        byte Max((byte R, byte G, byte B) c) => Math.Max(c.R, Math.Max(c.G, c.B));

        var night = Max(Seen((_, _) => (10, 12, 40)));
        var day = Max(Seen((_, y) => y < H / 2 ? (90, 160, 255) : (80, 140, 60)));
        Assert.True(night is > 20 and < 90 && day > 200, $"{night} {day}");
    }

    [Fact]
    public void FollowsSceneChange()
    {
        var colors = new ScreenColors();
        colors.Analyze(Picture((_, _) => (255, 0, 0)), W, H, Stride);
        colors.Move(0.4);
        Assert.True(colors.Now.R > 220, $"{colors.Now}");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2.5)]
    [InlineData(3.3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(7)]
    public void LimitsFlashes(double perSecond)
    {
        var colors = new ScreenColors();
        byte[] black = Picture((_, _) => (0, 0, 0)), white = Picture((_, _) => (255, 255, 255));
        LightEffectsTests.AssertCalm(Enumerable.Range(0, 1200).Select(i =>
        {
            var t = i / 60.0;
            if (i % 4 == 0)
            {
                colors.Analyze(t * perSecond % 1 < 0.5 ? white : black, W, H, Stride);
            }

            colors.Move(1 / 60.0);
            return (t, (double)colors.Now.R);
        }));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChoosesSmallMipLevel(bool isRedFirst)
    {
        const int width = 1366, height = 768, stride = width * 4 + 64;
        var screen = new byte[stride * height];

        for (var i = 0; i < width * height; i++)
        {
            // Red on the left, blue on the right.
            var isRed = i % width < width / 2;
            screen[i / width * stride + i % width * 4 + (isRed == isRedFirst ? 0 : 2)] = 200;
        }

        var tiny = new TinyPicture(screen, width, height, stride, isRedFirst);
        Assert.Equal((48, 26, 48 * 4), (tiny.Width, tiny.Height, tiny.Stride));
        Assert.Equal((byte[])[0, 0, 200, 0], tiny.Bgra[..4]);
        Assert.Equal((byte[])[200, 0, 0, 0], tiny.Bgra[^4..]);
    }

    [Fact]
    public void KeepsSmallScreenSize()
    {
        var tiny = new TinyPicture([1, 2, 3, 0, 5, 6, 7, 0], 2, 1, 8, false);
        Assert.Equal((byte[])[1, 2, 3, 0, 5, 6, 7, 0], tiny.Bgra);
    }

    [Fact]
    public void RecoversAfterError()
    {
        var opened = 0;
        var meter = new ScreenMeter(() => new RedScreen(isBroken: ++opened == 1), ex => ex is TimeoutException);
        Assert.Equal((0, 0, 0), meter.GetColor());
        Assert.True(SpinWait.SpinUntil(() => { Thread.Sleep(20); return meter.GetColor().R > 200; }, 10_000));
        Assert.Equal(2, opened);
    }

    private sealed class RedScreen(bool isBroken) : IScreenReader
    {
        public bool IsCurrent => true;
        public void Read(SeeScreen see) => see(isBroken ? throw new TimeoutException() : [0, 0, 255, 0], 1, 1, 4);
        public void Dispose() { }
    }

    [Fact]
    public void EffectUsesScreenAndBrightness()
    {
        var l = new LightingSettings { Mode = LightMode.Screen, Brightness = 0.5 };
        Assert.Equal((100, 50, 0), LightEffects.Color(l, new(), 3, 1, default, (200, 100, 0)));
        Assert.False(LightEffects.UsesColor(l.Mode) || LightEffects.UsesSpeed(l.Mode) || LightEffects.UsesMusic(l));
        Assert.True(new LightStrip(l, l.Mode).Moves);
    }
}
