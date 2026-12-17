// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Pad3D;
using Xunit;

namespace Dualsmith.Tests;

public class SnowTests
{
    [Theory]
    [InlineData(12, 14, false)]
    [InlineData(12, 15, true)]
    [InlineData(12, 31, true)]
    [InlineData(1, 1, true)]
    [InlineData(1, 14, true)]
    [InlineData(1, 15, false)]
    [InlineData(7, 1, false)]
    public void SnowsAroundNewYear(int month, int day, bool falls) =>
        Assert.Equal(falls, Snow.IsSeason(new DateTime(2026, month, day, 23, 59, 0)));

    [Fact]
    public void FlakesMoveSmoothly()
    {
        const float width = 1200, height = 800, step = 1 / 32f;
        for (var i = 0; i < Snow.CountFor(width, height); i++)
        {
            var before = Snow.GetFlake(i, width, height, 40);
            for (var time = 40 + step; time < 140; time += step)
            {
                var now = Snow.GetFlake(i, width, height, time);
                var moved = now.At - before.At;
                // Flakes only wrap around outside of the page.
                if (moved.Length() > 100)
                {
                    Assert.False(IsOnPage(before.At) && IsOnPage(now.At), $"flake {i} at {time}: {before.At} {now.At}");
                }
                else
                {
                    Assert.InRange(moved.Y / step, 5, 50);
                    Assert.InRange(moved.X / step, -20, 25);
                }

                before = now;
            }
        }

        static bool IsOnPage(Vector2 at) => at is { X: > 0 and < width, Y: > 0 and < height };
    }
}
