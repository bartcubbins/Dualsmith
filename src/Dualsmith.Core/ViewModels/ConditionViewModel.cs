// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.History;
using Dualsmith.Core.Settings;

namespace Dualsmith.ViewModels;

/// <summary>Result for one part of the controller.</summary>
public sealed record CheckRow(string Name, string Value, CheckResult Result);

/// <summary>Daily resting offset of a stick.</summary>
/// <param name="DeadZone">Drift covered by the configured dead zone, in percent.</param>
public sealed record StickCurve(string Name, (DateOnly Day, double Value)[] Days, double DeadZone)
{
    public string Text
    {
        get
        {
            if (Days.Length == 0) return Loc.T("health.NoDaysYet");

            var first = Days[0];
            var last = Days[^1];
            return Days.Length == 1
                ? Loc.F("health.NowOnly", last.Value)
                : Loc.F("health.NowAndThen", last.Value, first.Day.ToDateTime(default), first.Value);
        }
    }

    /// <summary>Maximum of the chart axis, rounded.</summary>
    public double Top
    {
        get
        {
            // Leave some headroom, then round up.
            var max = Days.Select(d => d.Value).Append(DeadZone).Max() * 1.15;
            return new[] { 4.0, 8, 12, 20 }.FirstOrDefault(t => t >= max, 40);
        }
    }
}

/// <summary>Press count of a button.</summary>
/// <param name="Part">Relative to the most used button, 0..1.</param>
public sealed record PressCount(string Name, string Value, double Part);

/// <summary>Usage counters for the full report.</summary>
/// <param name="Total">Total number of button presses.</param>
/// <param name="Groups">Other counters: sticks, time and connections.</param>
public sealed record UsageReport(string Total, PressCount[] Buttons, InfoGroup[] Groups)
{
    public static UsageReport From(UsageStats stats)
    {
        var max = Math.Max(1, stats.Buttons.Select(b => b.Value).DefaultIfEmpty().Max());
        var presses = stats.Buttons
            // Touching is not a press.
            .Where(b => b.Name != "info.TouchpadTouches")
            .Sum(b => (long)b.Value);
        InfoGroup[] groups =
        [
            InfoGroup.CreateGroup("", "common.Sticks", [.. stats.Sticks.Where(r => r.Kind != UsageKind.Text)]),
            InfoGroup.CreateGroup("", "info.UsageTime", stats.Time),
            InfoGroup.CreateGroup("", "info.ConnectionsAndBattery", stats.Connections)
        ];

        return new UsageReport(
            Loc.F("health.InTotal", InfoGroup.Count(presses)),
            [.. stats.Buttons.Select(b =>
                new PressCount(b.Name, InfoGroup.Count(b.Value), b.Value / (double)max))],
            [.. groups.Where(g => g.Rows.Length > 0)]);
    }
}

/// <summary>Contents of the report picture. Contains nothing that identifies the controller.</summary>
/// <param name="Usage">Only set in the full report.</param>
public sealed record ConditionReport(
    string Title,
    string About,
    CheckRow[] Rows,
    (string Name, string Value)[] Battery,
    StickCurve[] Sticks,
    UsageReport? Usage = null);

/// <summary>Wear of the controller: battery life and stick drift.</summary>
public sealed class ConditionViewModel : ObservableObject
{
    public static readonly (BatteryUse Use, string Name)[] Uses =
        [
            (BatteryUse.Plain, "health.WithoutLight"), (BatteryUse.Light, "health.WithLight"),
            (BatteryUse.Sound, "health.WithSound")
        ];

    private readonly PadHistory _history;
    private readonly DeviceProfile _profile;
    private readonly Func<BatteryUse> _use;
    private List<StickDay>? _days;

    /// <summary>Remaining battery life.</summary>
    public string Left { get; private set => SetProperty(ref field, value); } = "";
    public string LeftNote { get; private set => SetProperty(ref field, value); } = "";

    /// <summary>Life of a full battery for each entry of <see cref="Uses"/>.</summary>
    public string[] Full { get; private set { if (!field.SequenceEqual(value)) SetProperty(ref field, value); } } = [];

    public StickCurve[] Sticks { get; private set => SetProperty(ref field, value); } = [];

    /// <param name="use">What is currently using the battery.</param>
    public ConditionViewModel(PadHistory history, DeviceProfile profile, Func<BatteryUse> use)
    {
        _history = history;
        _profile = profile;
        _use = use;
    }

    public void Update(InputState s)
    {
        var use = _use();
        (Left, LeftNote) = TimeLeft(s, use);
        Full = [.. Uses.Select(u => BatteryLog.Full(_history, u.Use) is { } h ? Loc.F("health.About", Time(h)) : "-")];

        if (_days != _history.Sticks)
        {
            _days = _history.Sticks;
            Sticks =
            [
                new(
                    "common.LeftStick",
                    [.. _days.Select(d => (d.Day, d.Left))],
                    _profile.LeftStick.InnerDeadzone * 100),
                new(
                    "common.RightStick",
                    [.. _days.Select(d => (d.Day, d.Right))],
                    _profile.RightStick.InnerDeadzone * 100),
            ];
        }
    }

    private (string, string) TimeLeft(InputState s, BatteryUse use)
    {
        if (!s.IsFullReport) return ("-", "");
        if (s.Charging != ChargingState.Discharging) return ("-", "health.OnlyWithoutCable");

        if (BatteryLog.Left(_history, s.BatteryPercent, use) is not { } left)
        {
            return ("-", "health.LearnsFirst");
        }

        return (Loc.F("health.About", Time(left.Hours)), left.Exact
            ? Uses.First(u => u.Use == use).Name
            : "health.FromOtherUse");
    }

    // Rounded to ten minutes, because the estimate is not more accurate.
    private static string Time(double hours)
    {
        // This is an estimate, so round to tens of minutes, or to full hours above ten hours.
        var minutes = Math.Max(10, (int)Math.Round(hours * 6) * 10);
        return minutes < 60 ? Loc.F("health.Minutes", minutes)
            : minutes % 60 == 0 || minutes >= 600 ? Loc.F("health.Hours", (int)Math.Round(minutes / 60.0))
            : Loc.F("info.HoursMinutes", minutes / 60, minutes % 60);
    }

    /// <param name="about">Colour, connection and similar.</param>
    /// <param name="rows">Results of the tester.</param>
    /// <param name="usage">Counters for the full report.</param>
    public ConditionReport Report(string about, IEnumerable<CheckRow> rows, UsageStats? usage = null) =>
        new(
            Loc.T("health.Report"),
            about,
            [.. rows.Select(r => r.Result == CheckResult.Waiting ? r with { Value = Loc.T("health.NotChecked") } : r)],
            [.. Uses.Zip(Full, (u, f) => (Loc.T(u.Name), f)).Where(f => f.f != "-")],
            Sticks,
            usage == null ? null : UsageReport.From(usage));
}
