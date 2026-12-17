// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.Emulation;
using Xunit;

namespace Dualsmith.Tests;

public class DelayMeterTests
{
    // Sends a report every 10 ms between two times, each with the given delay.
    private static void Feed(DelayMeter meter, int from, int to, Func<int, double> lateMs)
    {
        for (var i = from * 100; i <= to * 100; i++)
        {
            var taken = (long)((i + 100) * 0.01 * Stopwatch.Frequency);
            meter.Add(taken - (long)(lateMs(i) / 1000 * Stopwatch.Frequency), taken);
        }
    }

    [Fact]
    public void ReportsLastFullSecond()
    {
        var meter = new DelayMeter();
        Assert.Null(meter.Last);

        Feed(meter, 0, 1, i => i == 50 ? 6 : 1);
        Assert.NotNull(meter.Last);
        Assert.Equal(1.05, meter.Last.AverageMs, 2);
        Assert.Equal(6, meter.Last.LongestMs, 2);

        Feed(meter, 1, 3, _ => 2);
        Assert.Equal((2, 2), (Math.Round(meter.Last.AverageMs, 2), Math.Round(meter.Last.LongestMs, 2)));
    }
}
