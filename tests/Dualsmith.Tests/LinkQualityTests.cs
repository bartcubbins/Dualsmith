// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public class LinkQualityTests
{
    private readonly LinkHistory _history = new();
    private readonly ReportCounter _counter;
    private readonly long _start = Stopwatch.GetTimestamp();
    private double _ms;
    private int _number;
    private ReportStats _stats = new();

    public LinkQualityTests() => _counter = new ReportCounter(isBluetooth: true, _history);

    // A report every 4 ms, with a gap after the given number of reports. pause: in milliseconds. Reports of this time
    // arrive late, all at once. lost: number of reports lost after each gap.
    private LinkQuality Play(double seconds, int every = int.MaxValue, double pause = 4, int lost = 0)
    {
        var last = LinkQuality.None;
        var end = _ms + seconds * 1000;
        for (var i = 1; _ms < end; i++)
        {
            var isLate = i % every == 0;
            _ms += isLate ? pause : 4;
            _number += isLate ? 1 + lost : 1;
            var state = new InputState
            {
                IsFullReport = true,
                CrcOk = true,
                SeqNo = (byte)(_number & 0x0F),
                ReceivedTicks = _start + (long)(_ms / 1000 * Stopwatch.Frequency)
            };
            _stats = _counter.Add(state) ?? _stats;
            last = _stats.Link;
        }

        return last;
    }

    [Fact]
    public void GoodLinkHasAllBars() => Assert.Equal(LinkQuality.Strong, Play(8));

    /// <summary>Measured on a computer without problems: three gaps per second of up to 27 ms.</summary>
    [Fact]
    public void IgnoresShortPauses() => Assert.Equal(LinkQuality.Strong, Play(8, every: 80, pause: 27));

    /// <summary>Measured on a computer that kept scanning for headphones: no losses, only delays.</summary>
    [Fact]
    public void LongPausesLowerQuality() => Assert.Equal(LinkQuality.Weak, Play(8, every: 6, pause: 45));

    [Fact]
    public void LostReportsLowerQuality()
    {
        Assert.Equal(LinkQuality.Good, Play(8, every: 100, lost: 1));
        Assert.Equal(LinkQuality.Weak, Play(8, every: 10, lost: 1));
    }

    [Fact]
    public void QualityRecovers()
    {
        Assert.Equal(LinkQuality.Weak, Play(6, every: 6, pause: 45));
        Assert.Equal(LinkQuality.Strong, Play(8));
    }

    [Fact]
    public void ChartShowsLastMinutes()
    {
        Play(130);
        var quiet = _history.Read(1000, 120);
        Assert.Equal(120, quiet.Length);
        Assert.All(quiet, p => Assert.Equal((4, 0), (Math.Round(p.LongestMs), p.Lost)));

        Play(3, every: 100, pause: 120, lost: 2);
        var curve = new LinkCurve(_history.Read(1000, 120), 1000, 120);
        Assert.Equal(120, Math.Round(curve.Points[^1].LongestMs));
        Assert.True(curve.Points[^1].Lost > 0);
        Assert.Equal(200, curve.Top);
        Assert.Equal((1, 0), (curve.Place(119), curve.Place(0)));
        // The first point is at the right edge.
        Assert.Equal(1, new LinkCurve([default], 1000, 120).Place(0));
    }

    /// <summary>No gap or loss may be missed, regardless of the time per data point.</summary>
    [Theory]
    [InlineData(250)]
    [InlineData(500)]
    [InlineData(5000)]
    public void SpeedDoesNotChangePauses(int pointMs)
    {
        Play(20);
        Play(2, every: 100, pause: 120, lost: 2);
        Play(20);
        var points = _history.Read(pointMs, 60);
        Assert.InRange(points.Length, 41_000 / pointMs, 43_000 / pointMs);
        Assert.Equal(120, Math.Round(points.Max(p => p.LongestMs)));
        Assert.Equal(_history.Read(LinkHistory.PartMs, 60).Sum(p => p.Lost), points.Sum(p => p.Lost));
        Assert.Equal(points.Length, _history.GetCount(pointMs));
    }

    [Fact]
    public void KeepsTenMinutes()
    {
        Play(LinkHistory.SecondsKept + 30);
        Assert.Equal(LinkHistory.SecondsKept, _history.Read(1000, LinkHistory.SecondsKept).Length, 1.0);
        Assert.Equal(30, _history.Read(1000, 30).Length);
    }

    /// <summary>Nothing is reported while the controller is silent. The time is added once it returns.</summary>
    [Fact]
    public void ChartHasNoGaps()
    {
        Play(2.1);
        var before = _history.Read(1000, 120).Length;
        _ms += 5000;
        Play(1);
        var points = _history.Read(1000, 120);
        Assert.InRange(points.Length, before + 5, before + 7);
        Assert.Equal(5, points.Count(p => p.LongestMs > 4900), 1.0);
        // Longer gaps are clipped.
        Assert.Equal(200, new LinkCurve(points, 1000, 120).Top);
    }

    [Fact]
    public void DotsDoNotOverlap()
    {
        var curve = new LinkCurve([.. Enumerable.Repeat(new LinkPoint(4, 1), 1200)], 250, 300);
        Assert.InRange(curve.Losses(width: 600).Count(), 100, 121);
        Assert.Empty(new LinkCurve([new LinkPoint(900, 0)], 250, 300).Losses(600));
    }

    [Fact]
    public void ChartChangesOnlyWithNewPoint()
    {
        // Not one of the options.
        var settings = new LinkChartSettings { PointMs = 7 };
        var saved = 0;
        var vm = new LinkChartViewModel(settings, () => saved++);
        Assert.Equal(LinkChartSettings.UsualPointMs, vm.PointMs.Value);

        Play(3.1);
        vm.Update(_history, LinkQuality.Good);
        var curve = vm.Curve;
        Assert.Equal(3, curve.Points.Length);
        Assert.NotEqual("", vm.QualityText);

        Play(0.1);
        vm.Update(_history, LinkQuality.None);
        Assert.Same(curve, vm.Curve);
        Assert.Equal("", vm.QualityText);

        vm.PointMs.Value = 250;
        vm.Update(_history, LinkQuality.None);
        Assert.Equal(12, vm.Curve.Points.Length);
        Assert.Equal((250, 1), (settings.PointMs, saved));
    }

    [Fact]
    public void CableHasNoQuality()
    {
        var counter = new ReportCounter(isBluetooth: false, new LinkHistory());
        counter.Add(new InputState { ReceivedTicks = _start });
        var stats = counter.Add(new InputState { ReceivedTicks = _start + 9 * Stopwatch.Frequency });
        Assert.Equal(LinkQuality.None, stats!.Link);
    }
}
