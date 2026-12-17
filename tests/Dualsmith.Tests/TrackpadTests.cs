// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;
using Xunit;

namespace Dualsmith.Tests;

public class TrackpadTests
{
    private sealed class Log : IMouseOutput
    {
        public readonly List<string> Clicks = [];
        public int X, Y, Up, Right;
        void IMouseOutput.Move(int dx, int dy) { X += dx; Y += dy; }
        void IMouseOutput.Left(bool down) => Clicks.Add(down ? "L+" : "L-");
        void IMouseOutput.Right(bool down) => Clicks.Add(down ? "R+" : "R-");
        void IMouseOutput.Wheel(int delta) => Up += delta;
        void IMouseOutput.WheelSideways(int delta) => Right += delta;
        public override string ToString() => string.Join(" ", Clicks);
    }

    private readonly Log _mouse = new();
    private readonly TrackpadSettings _settings = new();
    private readonly TrackpadMouse _pad;
    private double _time = 1;
    private byte _id;

    public TrackpadTests() => _pad = new TrackpadMouse(_mouse);

    // One report every 4 ms. Fingers move in a straight line by the given distance.
    private void Touch(
        double seconds,
        int fingers = 1,
        int dx = 0,
        int dy = 0,
        bool press = false,
        int x = 700,
        int y = 400,
        bool sameTouch = false)
    {
        if (fingers > 0 && !sameTouch)
        {
            _id++;
        }

        var steps = (int)Math.Round(seconds / 0.004);
        for (var i = 0; i < steps; i++)
        {
            var k = steps < 2 ? 0 : i / (double)(steps - 1);

            TouchPoint Finger(int n) =>
                new(n < fingers, (byte)(_id + n * 100), (ushort)(x + n * 300 + dx * k), (ushort)(y + dy * k));

            _pad.Feed(new InputState
            {
                IsFullReport = true,
                ReceivedTicks = (long)(_time * Stopwatch.Frequency),
                Touch0 = Finger(0),
                Touch1 = Finger(1),
                Buttons = press ? Buttons.Touchpad : Buttons.None,
            }, _settings);
            _time += 0.004;
        }
    }

    private void Nothing(double seconds) => Touch(seconds, 0);

    [Fact]
    public void OneFingerMovesPointer()
    {
        Touch(0.4, dx: 400);
        Assert.InRange(_mouse.X, 100, 600);
        Assert.Equal(0, _mouse.Y);
        var x = _mouse.X;
        Nothing(0.5);
        Touch(0.3, x: 100, y: 900);
        Assert.Equal((x, 0, ""), (_mouse.X, _mouse.Y, _mouse.ToString()));
    }

    [Fact]
    public void SwipeAcceleration()
    {
        Touch(2, dx: 800);
        var slow = _mouse.X;
        Nothing(0.5);
        Touch(0.15, dx: 800);
        Assert.True(_mouse.X - slow > slow * 1.5, $"{slow} {_mouse.X - slow}");
    }

    [Fact]
    public void TapsClickOnceOrTwice()
    {
        Touch(0.08, dx: 10);
        Nothing(0.5);
        Assert.Equal(("L+ L-", 0), (_mouse.ToString(), _mouse.X));
        Touch(0.08);
        Nothing(0.08);
        Touch(0.08);
        Nothing(0.5);
        Assert.Equal("L+ L- L+ L- L+ L-", _mouse.ToString());
    }

    [Fact]
    public void LongTouchIsNotAClick()
    {
        Touch(0.6);
        Nothing(0.5);
        Assert.Equal("", _mouse.ToString());
    }

    [Fact]
    public void TapToClickCanBeDisabled()
    {
        _settings.TapToClick = false;
        Touch(0.08);
        Touch(0.08, 2);
        Nothing(0.5);
        Assert.Equal("", _mouse.ToString());
    }

    [Fact]
    public void TapAndTouchAgainDrags()
    {
        Touch(0.08);
        Nothing(0.08);
        Touch(0.5, dx: 300);
        Assert.Equal("L+", _mouse.ToString());
        Assert.True(_mouse.X > 50);
        Nothing(0.1);
        Assert.Equal("L+ L-", _mouse.ToString());
    }

    [Fact]
    public void TwoFingerTapIsRightClick()
    {
        Touch(0.02);
        _id--;
        Touch(0.06, 2);
        _id--;
        Touch(0.02);
        Nothing(0.5);
        Assert.Equal(("R+ R-", 0, 0), (_mouse.ToString(), _mouse.X, _mouse.Up));
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, -1)]
    public void TwoFingerScrollHasInertia(bool natural, int sign)
    {
        _settings.NaturalScroll = natural;
        Touch(0.3, 2, dy: 500);
        var up = _mouse.Up * sign;
        Assert.InRange(up, 300, 600);
        Nothing(1.5);
        Assert.True(_mouse.Up * sign > up + 60);
        up = _mouse.Up;
        Nothing(1);
        Assert.Equal((up, 0, 0, ""), (_mouse.Up, _mouse.Right, _mouse.X, _mouse.ToString()));
    }

    [Fact]
    public void HorizontalScrollIsLocked()
    {
        Touch(0.3, 2, dx: 500, dy: 60);
        Assert.Equal(0, _mouse.Up);
        // The page follows the fingers to the right.
        Assert.True(_mouse.Right < -200);
    }

    [Theory]
    [InlineData(700, 400, 1, "L+ L-")]
    [InlineData(1700, 900, 1, "R+ R-")]
    [InlineData(700, 400, 2, "R+ R-")]
    public void PressIsButton(int x, int y, int fingers, string expected)
    {
        Touch(0.05, fingers, x: x, y: y);
        Touch(0.1, fingers, press: true, x: x, y: y, sameTouch: true);
        Touch(0.05, fingers, x: x, y: y, sameTouch: true);
        Nothing(0.5);
        Assert.Equal((expected, 0), (_mouse.ToString(), _mouse.X));
    }

    [Fact]
    public void PressAndMoveDrags()
    {
        Touch(0.5, dx: 400, press: true);
        Assert.Equal("L+", _mouse.ToString());
        Assert.True(_mouse.X > 100);
    }

    [Fact]
    public void ReleaseClearsButtons()
    {
        Touch(0.2, press: true);
        _pad.Release();
        _pad.Release();
        Assert.Equal("L+ L-", _mouse.ToString());
    }
}
