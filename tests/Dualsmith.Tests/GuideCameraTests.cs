// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public class GuideCameraTests
{
    private const double Width = 900, Height = 562.5, Frame = 1 / 60.0;

    private static readonly GuideView Switch = new(900, 500, 60, 30, 90), List = new(20, 120, 240, 40, 90);

    private readonly GuideCamera _camera = new(1200, 750);

    private void Run(GuideView? at, double seconds, Action? each = null)
    {
        for (var t = 0.0; t < seconds; t += Frame)
        {
            _camera.Update(Frame, Width, Height, at);
            each?.Invoke();
        }
    }

    [Fact]
    public void StartsWithWholeWindow()
    {
        Run(null, Frame);
        Assert.Equal((0.75, 0d, 0d), (_camera.Scale, _camera.Left, _camera.Top));
    }

    [Fact]
    public void MovesToTarget()
    {
        Run(null, Frame);
        Run(Switch, 3);
        Assert.Equal(1.05, _camera.Scale, 3);
        Assert.InRange(930 * _camera.Scale + _camera.Left, 0, Width);
        Assert.InRange(515 * _camera.Scale + _camera.Top, 0, Height);
    }

    /// <summary>There is briefly no target between two scene elements, which must not be visible.</summary>
    [Fact]
    public void StaysWithoutTarget()
    {
        Run(Switch, Frame);
        var before = (_camera.Scale, _camera.Left, _camera.Top);
        Run(null, 1);
        Assert.Equal(before.Scale, _camera.Scale, 6);
        Assert.Equal(before.Left, _camera.Left, 6);
        Assert.Equal(before.Top, _camera.Top, 6);
        _camera.SkipAnimation(forget: true);
        Run(null, Frame);
        Assert.Equal(0.75, _camera.Scale, 6);
    }

    [Fact]
    public void MovesSmoothlyWithoutOvershoot()
    {
        Run(null, Frame);
        double scale = _camera.Scale, left = _camera.Left, scaleSpeed = 0, leftSpeed = 0;

        void Check()
        {
            var (a, b) = (_camera.Scale - scale, _camera.Left - left);
            // Zoom change per frame.
            Assert.InRange(Math.Abs(a - scaleSpeed), 0, 0.003);
            // Pixels per frame.
            Assert.InRange(Math.Abs(b - leftSpeed), 0, 3);
            (scale, left, scaleSpeed, leftSpeed) = (_camera.Scale, _camera.Left, a, b);
            Assert.InRange(_camera.Scale, 0.75 - 1e-9, 1.05 + 1e-3);
        }

        // Reverses before it has arrived.
        Run(Switch, 0.4, Check);
        Run(List, 0.5, Check);
        Run(new GuideView(0, 0, 1200, 750, 0), 3, Check);
        Assert.Equal(0.75, _camera.Scale, 3);
    }

    [Fact]
    public void StaysInsideWindow()
    {
        Run(null, Frame);

        void Check()
        {
            Assert.InRange(_camera.Left, Width - 1200 * _camera.Scale - 0.01, 0.01);
            Assert.InRange(_camera.Top, Height - 750 * _camera.Scale - 0.01, 0.01);
        }

        Run(new GuideView(1150, 700, 40, 40, 90), 2, Check);
        Run(new GuideView(0, 0, 40, 40, 90), 3, Check);
    }

    [Fact]
    public void IndependentOfFrameRate()
    {
        var other = new GuideCamera(1200, 750);
        Run(null, Frame);
        other.Update(Frame, Width, Height, null);
        for (var i = 0; i < 60; i++)
        {
            _camera.Update(1 / 120.0, Width, Height, List);
            _camera.Update(1 / 120.0, Width, Height, List);
            other.Update(1 / 60.0, Width, Height, List);
        }

        Assert.Equal(other.Scale, _camera.Scale, 6);
        Assert.Equal(other.Left, _camera.Left, 6);
    }
}
