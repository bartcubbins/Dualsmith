// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Pad3D;
using Xunit;

namespace Dualsmith.Tests;

public class PadOrbitTests
{
    private readonly PadOrbit _orbit = new();

    // Runs until the rotation has stopped.
    private Quaternion Settle()
    {
        var q = Quaternion.Identity;
        for (var i = 0; i < 300; i++)
        {
            q = _orbit.Step(0.016f, 0.2f, default, null);
        }

        return q;
    }

    private static float Between(Quaternion a, Quaternion b) =>
        2 * MathF.Acos(Math.Min(1, MathF.Abs(Quaternion.Dot(a, b))));

    [Theory]
    [InlineData(10)]
    [InlineData(-10)]
    public void LimitsVerticalRotation(float y)
    {
        _orbit.Drag(1, y);
        Assert.True(Vector3.Transform(Vector3.UnitY, Settle()).Y > 0);
    }

    [Fact]
    public void RotatesFullyHorizontally()
    {
        var start = Settle();
        _orbit.Drag(2 * MathF.PI, 0);
        Assert.InRange(Between(start, Settle()), 0, 0.01);
    }

    [Fact]
    public void ReturnsAfterDelay()
    {
        var orbit = new PadOrbit { ReturnsAfter = 3 };

        Quaternion Pass(float seconds)
        {
            var q = Quaternion.Identity;
            for (var i = 0; i < seconds * 60; i++)
            {
                q = orbit.Step(1 / 60f, 0.4f, default, null);
            }

            return q;
        }

        var start = Pass(5);
        orbit.IsHeld = true;
        orbit.Drag(2, 0.5f);
        // Held for any time.
        var turned = Pass(10);
        Assert.True(Between(start, turned) > 1.5f);
        orbit.IsHeld = false;
        Assert.InRange(Between(turned, Pass(2.8f)), 0, 0.001);
        // Starts slowly.
        Assert.InRange(Between(turned, Pass(0.3f)), 0.0005, 0.3);
        Assert.InRange(Between(start, Pass(3)), 0, 0.01);
    }

    [Fact]
    public void ReturnsToRest()
    {
        var start = Settle();
        _orbit.Drag(2, 1.7f);
        Settle();
        _orbit.Reset();
        Assert.InRange(Between(start, Settle()), 0, 0.001);
    }
}
