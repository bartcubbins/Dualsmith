// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.History;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public class BatteryLogTests
{
    private readonly PadHistory _h = new();
    private readonly BatteryLog _log;
    private double _now = 1000;
    private DateTime _clock = new(2026, 1, 1, 12, 0, 0);

    public BatteryLogTests() => _log = new BatteryLog(_h, () => { });

    private void Use(
        double minutes,
        byte percent,
        BatteryUse use = BatteryUse.Light,
        ChargingState charging = ChargingState.Discharging)
    {
        for (var i = 0; i < minutes * 60; i += 2)
        {
            _log.Feed(
                _now,
                _clock,
                new InputState { IsFullReport = true, BatteryPercent = percent, Charging = charging },
                use);
            (_now, _clock) = (_now + 2, _clock.AddSeconds(2));
        }
    }

    private void Pause(double hours) => (_now, _clock) = (_now + hours * 3600, _clock.AddHours(hours));

    [Fact]
    public void LearnsFromFullSteps()
    {
        Use(20, 85);
        Assert.Null(BatteryLog.Left(_h, 85, BatteryUse.Light));
        Use(60, 75);
        // The start of the 85% step is unknown.
        Assert.Empty(_h.Battery);
        Use(30, 65);
        Assert.Equal((BatteryUse.Light, 60.0), (_h.Battery[0].Use, Math.Round(_h.Battery[0].Minutes, 1)));
        var (hours, exact) = BatteryLog.Left(_h, 65, BatteryUse.Light)!.Value;
        // Six and a half steps.
        Assert.InRange(hours, 6.4, 6.6);
        Assert.True(exact);
        Assert.False(BatteryLog.Left(_h, 65, BatteryUse.Sound)!.Value.Exact);
        Assert.Equal(
            (10.0, null),
            (Math.Round(BatteryLog.Full(_h, BatteryUse.Light)!.Value, 1), BatteryLog.Full(_h, BatteryUse.Sound)));
    }

    [Fact]
    public void IgnoresBreaksAndRestartsAfterCharge()
    {
        Use(5, 85);
        Use(30, 75);
        Pause(8);
        Use(30, 75);
        Use(1, 65);
        Assert.InRange(Assert.Single(_h.Battery).Minutes, 59, 61);

        Use(10, 65, charging: ChargingState.Charging);
        Assert.Null(_h.Now);
        Use(5, 75);
        Use(40, 65);
        // May have been charged elsewhere.
        Pause(20);
        Use(40, 65);
        Use(1, 55);
        Assert.Single(_h.Battery);
    }

    [Fact]
    public void IgnoresMixedSteps()
    {
        Use(5, 85);
        Use(30, 75, BatteryUse.Plain);
        Use(30, 75, BatteryUse.Sound);
        Use(1, 65);
        Assert.Empty(_h.Battery);
    }

    [Fact]
    public void IgnoresFluctuatingLevel()
    {
        Use(5, 85);
        for (var i = 0; i < 10; i++)
        {
            Use(2, 75);
            Use(2, 85);
        }

        Use(10, 75);
        Use(1, 65);
        Assert.InRange(Assert.Single(_h.Battery).Minutes, 49, 51);
    }
}

public class StickRestLogTests
{
    private readonly PadHistory _h = new();
    private readonly StickRestLog _log;
    private readonly Reports _reports = new();
    private DateOnly _day = new(2026, 1, 1);

    public StickRestLogTests() => _log = new StickRestLog(_h, () => { });

    private void Lie(double seconds, byte x) => _reports.Run(seconds, s => _log.Feed(s, null, _day), s => s.LeftX = x);

    private void PickUp() => _reports.Run(0.5, s => _log.Feed(s, null, _day), s =>
    {
        s.LeftX = 255;
        s.Buttons = Buttons.Cross;
    });

    [Fact]
    public void OneEntryPerDay()
    {
        Lie(10, 133);
        Assert.Equal(1, Assert.Single(_h.Sticks).Count);
        Assert.InRange(_h.Sticks[0].Left, 3.5, 5);
        PickUp();
        // Too short.
        Lie(2, 133);
        PickUp();
        Lie(5, 128);
        Assert.Equal(2, Assert.Single(_h.Sticks).Count);
        Assert.InRange(_h.Sticks[0].Left, 1.7, 2.7);
        _day = _day.AddDays(1);
        PickUp();
        // An object is resting on the stick.
        Lie(5, 200);
        Assert.Single(_h.Sticks);
        PickUp();
        Lie(5, 140);
        Assert.Equal(2, _h.Sticks.Count);
    }
}

public class ConditionTests
{
    private readonly PadHistory _h = new()
    {
        Sticks = [new(new(2026, 1, 1), 3, 0.01, 0, 0, 0.02), new(new(2026, 2, 1), 3, 0.03, 0, 0, 0.05)]
    };

    private readonly DeviceProfile _p = new();
    private readonly ConditionViewModel _vm;

    public ConditionTests() => _vm = new ConditionViewModel(_h, _p, () => BatteryUse.Light);

    [Fact]
    public void ReportContainsCheckAndHistory()
    {
        _vm.Update(new InputState { IsFullReport = true, BatteryPercent = 85 });
        var report = _vm.Report(
            "black",
            [new("emulation.Buttons", "3 left", CheckResult.Waiting), new("common.Sticks", "fine", CheckResult.Good)]);
        Assert.Equal("black", report.About);
        Assert.Equal([Loc.T("health.NotChecked"), "fine"], report.Rows.Select(r => r.Value));
        Assert.Equal(2, report.Sticks.Length);
        Assert.Equal([3.0, 5.0], report.Sticks.Select(c => Math.Round(c.Days[^1].Value, 1)));
    }

    [Fact]
    public void RoundTrip()
    {
        var path = Path.Combine(Path.GetTempPath(), $"history-{Guid.NewGuid():N}.json");
        try
        {
            var store = new HistoryStore(path);
            var h = store.Get("A");
            h.Sticks = _h.Sticks;
            h.Battery = [new(new(2026, 1, 1), BatteryUse.Sound, 33)];
            store.SaveNow();

            var read = new HistoryStore(path).Get("A");
            Assert.Equal(_h.Sticks, read.Sticks);
            Assert.Equal(h.Battery, read.Battery);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
