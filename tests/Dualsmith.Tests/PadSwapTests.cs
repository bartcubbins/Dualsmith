// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Pad3D;
using Xunit;

public class PadSwapTests
{
    private static readonly PadPlace
        Front = new(new Vector2(500, 300), 1, 1),
        Behind = new(new Vector2(900, 150), 0.25f, 0.5f);

    private static PadSwap After(double part)
    {
        var swap = new PadSwap(Front, Behind);
        swap.Step(part * PadSwap.Seconds);
        return swap;
    }

    private static void Same(PadPlace expected, PadPlace actual)
    {
        Assert.InRange(Vector2.Distance(expected.Middle, actual.Middle), 0, 0.01f);
        Assert.Equal(expected.Scale, actual.Scale, 0.001f);
        Assert.Equal(expected.Opacity, actual.Opacity, 0.001f);
    }

    [Fact]
    public void SwapsPlaces()
    {
        var start = After(0);
        Same(Behind, start.Coming);
        Same(Front, start.Going);
        Assert.False(start.IsOver);

        var end = After(1);
        Same(Front, end.Coming);
        Same(Behind, end.Going);
        Assert.True(end.IsOver);
        // Otherwise it would jump at the end.
        Assert.Equal(0, end.Yaw, 0.001f);
    }

    [Fact]
    public void IncomingPassesInFront()
    {
        var half = After(0.5);
        Assert.True(half.Coming.Scale > half.Going.Scale * 1.2f);
        Assert.InRange(half.Coming.Middle.Y - half.Going.Middle.Y, 10, 60);
    }
}
