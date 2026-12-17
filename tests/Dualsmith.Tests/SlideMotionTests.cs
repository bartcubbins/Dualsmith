// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Xunit;

namespace Dualsmith.Tests;

public class SlideMotionTests
{
    [Fact]
    public void ReachesEndMonotonically()
    {
        SlideMotion[] all = [SlideMotion.PopupIn, SlideMotion.NoticeIn, SlideMotion.Out, SlideMotion.PushedOut];
        foreach (var motion in all)
        {
            var way = Enumerable.Range(0, 101).Select(i => motion.Ease(i / 100.0)).ToList();
            Assert.Equal(0, way[0]);
            Assert.Equal(1, way[^1]);
            Assert.Equal(way.Order(), way);
        }
    }

    [Fact]
    public void EasesInAndOut()
    {
        // Midpoints of cubic-bezier(0, 0, 0, 1) and cubic-bezier(1, 0, 1, 1).
        Assert.Equal(0.5, SlideMotion.PopupIn.Ease(0.125), 6);
        Assert.Equal(0.5, SlideMotion.Out.Ease(0.875), 6);
    }
}
