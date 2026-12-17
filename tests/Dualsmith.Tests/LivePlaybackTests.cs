// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Remote;
using Xunit;

namespace Dualsmith.Tests;

public sealed class LivePlaybackTests
{
    // Radians per second.
    private const double Speed = 2;

    private static LiveState Turned(double time, Buttons buttons = Buttons.None, uint clock = 0, byte stick = 128) =>
        new(
            new InputState
            {
                IsFullReport = true,
                SensorTimestamp = unchecked(clock + (uint)(time * 3_000_000)),
                Buttons = buttons,
                LeftX = stick
            },
            new byte[48],
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)(time * Speed)));

    private static double Angle(LiveState s) => 2 * Math.Atan2(s.Rotation.Y, s.Rotation.W);

    // A steady rotation that arrives at irregular intervals. Returns the angle of every frame at 120 Hz.
    private static List<double> Play(LivePlayback playback, Func<int, double> late, uint clock = 0)
    {
        var arrivals = new Queue<(double At, LiveState State)>();
        var last = 0.0;

        for (var i = 0; i < 180; i++)
        {
            var time = i * 0.016;
            // TCP preserves the order.
            last = Math.Max(last, time + 0.003 + late(i));
            arrivals.Enqueue((last, Turned(time, clock: clock)));
        }

        var shown = new List<double>();
        for (var now = 0.5; now < 2.8; now += 1 / 120.0)
        {
            while (arrivals.TryPeek(out var a) && a.At <= now)
            {
                arrivals.Dequeue();
                playback.Add(a.State, a.At);
            }

            shown.Add(Angle(playback.At(now)!));
        }

        return shown;
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(uint.MaxValue - 3_000_000)] // the sensor clock wraps around during the test
    public void SmoothsJitter(uint clock)
    {
        var random = new Random(1);
        var playback = new LivePlayback();
        var shown = Play(playback, i => i % 7 == 0 ? 0.03 : random.NextDouble() * 0.012, clock);
        // Needs a moment to estimate the delay.
        var steps = shown.Zip(shown.Skip(1), (a, b) => b - a).Skip(120).ToList();
        const double even = Speed / 120;

        Assert.All(steps, s => Assert.InRange(s, even * 0.6, even * 1.4));
        Assert.InRange(playback.Delay, 0.03, 0.08);
    }

    [Fact]
    public void LowDelayOnGoodNetwork()
    {
        var playback = new LivePlayback();
        Play(playback, _ => 0);
        Assert.InRange(playback.Delay, 0.016, 0.03);
    }

    [Fact]
    public void ButtonsAreNotInterpolated()
    {
        var playback = new LivePlayback();
        playback.Add(Turned(0, stick: 100), 10);
        playback.Add(Turned(0.02, Buttons.Cross, stick: 200), 10.02);
        Assert.Equal(100, playback.At(10.02)!.Input.LeftX);
        // 24 ms after its arrival.
        var middle = playback.At(10.034)!.Input;

        Assert.InRange((int)middle.LeftX, 140, 160);
        Assert.False(middle.IsPressed(Buttons.Cross));
        var end = playback.At(10.1)!.Input;
        Assert.Equal((200, true), ((int)end.LeftX, end.IsPressed(Buttons.Cross)));
    }

    [Fact]
    public void WorksWithoutClock()
    {
        var playback = new LivePlayback();

        LiveState Simple(byte stick) => new(new InputState { LeftX = stick }, [], Quaternion.Identity);

        Assert.Null(playback.At(1));
        for (var i = 0; i < 20; i++)
        {
            playback.Add(Simple((byte)(i * 10)), 1 + i * 0.02);
        }

        Assert.Equal(190, playback.At(2)!.Input.LeftX);
        playback.Clear();
        Assert.Null(playback.At(2.1));
    }

    [Fact]
    public void RepeatedReportUpdatesOnlyLight()
    {
        var playback = new LivePlayback();
        playback.Add(Turned(0), 1);
        var lit = Turned(0);
        lit.Output[45] = 255;
        playback.Add(lit, 1.02);
        Assert.Equal(255, playback.At(1.03)!.Output[45]);
    }
}
