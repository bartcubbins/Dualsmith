// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Drawing;
using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Xunit;

namespace Dualsmith.Tests;

public class NoticePlaceTests
{
    private static readonly Rectangle Screen = new(0, 0, 1920, 1080), Work = new(0, 0, 1920, 1032);
    private static readonly Size Notice = new(364, 92);

    private static Point Open(NoticeCorner corner) => NoticePlace.Open(corner, Work, Notice, 12);

    private static Point Away(NoticeCorner corner, NoticeWay way, params Rectangle[] others) =>
        NoticePlace.GetSlideOutPoint(corner, way, Screen, Open(corner), Notice, p => !others.Any(o => o.Contains(p)));

    [Theory]
    [InlineData(NoticeCorner.BottomRight, 1544, 928)]
    [InlineData(NoticeCorner.BottomLeft, 12, 928)]
    [InlineData(NoticeCorner.TopRight, 1544, 12)]
    [InlineData(NoticeCorner.TopLeft, 12, 12)]
    public void StaysInChosenCorner(NoticeCorner corner, int x, int y) =>
        Assert.Equal(new Point(x, y), Open(corner));

    [Theory]
    [InlineData(NoticeCorner.BottomRight, NoticeWay.Side, 1920, 928)]
    [InlineData(NoticeCorner.BottomRight, NoticeWay.Edge, 1544, 1080)]
    [InlineData(NoticeCorner.TopLeft, NoticeWay.Side, -364, 12)]
    [InlineData(NoticeCorner.TopLeft, NoticeWay.Edge, 12, -92)]
    public void StartsOutsideScreen(NoticeCorner corner, NoticeWay way, int x, int y)
    {
        var away = Away(corner, way);
        Assert.Equal(new Point(x, y), away);
        Assert.False(new Rectangle(away, Notice).IntersectsWith(Screen));
    }

    [Fact]
    public void DoesNotCrossOtherMonitor()
    {
        var right = new Rectangle(1920, 0, 1920, 1080);
        var below = new Rectangle(0, 1080, 1920, 1080);

        Assert.Equal(new Point(1544, 1080), Away(NoticeCorner.BottomRight, NoticeWay.Side, right));
        Assert.Equal(new Point(1920, 928), Away(NoticeCorner.BottomRight, NoticeWay.Edge, below));
        Assert.Equal(new Point(-364, 928), Away(NoticeCorner.BottomLeft, NoticeWay.Side, right));
        // No free edge: keep the configured position.
        Assert.Equal(new Point(1920, 928), Away(NoticeCorner.BottomRight, NoticeWay.Side, right, below));
    }

    // Moves at a constant speed, sampled 100 times per second, and releases.
    private static (SwipeEnd End, double Offset) Swipe(bool toTheRight, double by, double seconds, double rest = 0)
    {
        var swipe = new NoticeSwipe(toTheRight, Notice.Width);
        swipe.Start(1000, 0);

        for (var t = 0.01; t <= seconds + 0.001; t += 0.01)
        {
            swipe.Move(1000 + by * t / seconds, t);
        }

        return (swipe.End(seconds + rest), swipe.Offset);
    }

    [Theory]
    [InlineData(true, 200, 1, SwipeEnd.Away)]   // far enough
    [InlineData(true, 60, 1, SwipeEnd.Back)]    // not far and slow
    [InlineData(true, 60, 0.08, SwipeEnd.Away)] // a short flick
    [InlineData(true, 3, 0.2, SwipeEnd.Click)]
    [InlineData(true, -300, 0.2, SwipeEnd.Back)]
    [InlineData(false, -200, 1, SwipeEnd.Away)]
    [InlineData(false, 200, 0.1, SwipeEnd.Back)]
    public void ClosesOnlyTowardsEdge(bool toTheRight, double by, double seconds, SwipeEnd end) =>
        Assert.Equal(end, Swipe(toTheRight, by, seconds).End);

    [Fact]
    public void HoldingStillDoesNotClose() => Assert.Equal(SwipeEnd.Back, Swipe(true, 60, 0.08, rest: 0.5).End);

    [Fact]
    public void ResistsWrongDirection()
    {
        Assert.Equal(100, Swipe(true, 100, 1).Offset, 3);
        Assert.InRange(Swipe(true, -100, 1).Offset, -20, -1);
    }

    [Fact]
    public void ReturningDoesNotClose()
    {
        var swipe = new NoticeSwipe(true, Notice.Width);
        swipe.Start(0, 0);
        swipe.Move(250, 0.3);
        swipe.Move(200, 0.32);
        swipe.Move(150, 0.34);
        Assert.Equal(SwipeEnd.Back, swipe.End(0.35));
    }
}
