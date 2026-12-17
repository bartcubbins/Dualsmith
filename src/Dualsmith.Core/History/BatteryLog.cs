// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.History;

/// <summary>Learns the battery life with and without lighting and audio.</summary>
/// <param name="changed">Called when there is new data to save.</param>
public sealed class BatteryLog(PadHistory history, Action changed)
{
    private const int Remembered = 60, Used = 10;

    // The minimum share of the time for a step to count for one kind of use.
    private const double MinShare = 0.75;

    // In minutes. Values outside this range are not plausible: the controller was charged or the level jumped.
    private const double Min = 8, Max = 600;
    private static readonly TimeSpan LongestBreak = TimeSpan.FromHours(12);

    private double _last = double.NaN;

    /// <summary>Call about once a second.</summary>
    /// <param name="now">Monotonic time in seconds.</param>
    public void Feed(double now, DateTime clock, InputState s, BatteryUse use)
    {
        if (!s.IsFullReport) return;

        var minutes = now - _last is > 0 and < 10 and var seconds ? seconds / 60 : 0;
        _last = now;
        var step = history.Now;

        if (s.Charging != ChargingState.Discharging)
        {
            history.Now = null;
            if (step != null)
            {
                changed();
            }

            return;
        }

        int percent = s.BatteryPercent;
        var pause = step == null ? TimeSpan.Zero : clock - step.Seen;
        if (step == null
            || pause > LongestBreak
            || pause < TimeSpan.FromMinutes(-5)
            || percent > step.Percent + 10
            || (percent > step.Percent && pause.TotalMinutes > 10))
        {
            history.Now = new OpenStep(percent, false, 0, 0, 0, clock);
            return;
        }

        step = step with
        {
            Seen = clock,
            Plain = step.Plain + (use == BatteryUse.Plain ? minutes : 0),
            Light = step.Light + (use == BatteryUse.Light ? minutes : 0),
            Sound = step.Sound + (use == BatteryUse.Sound ? minutes : 0),
        };
        // The level fluctuates slightly between two steps.
        if (percent >= step.Percent)
        {
            history.Now = step;
            return;
        }

        if (step.FromStart
            && GetLevel(step.Percent) - GetLevel(percent) == 1
            && step.Minutes is > Min and < Max
            && GetUse(step) is { } used)
        {
            history.Battery = [.. history.Battery.TakeLast(Remembered - 1), new BatteryStep(clock, used, step.Minutes)];
        }

        history.Now = new OpenStep(percent, true, 0, 0, 0, clock);
        changed();
    }

    private static BatteryUse? GetUse(OpenStep s) =>
        s.Plain >= s.Minutes * MinShare ? BatteryUse.Plain
            : s.Light >= s.Minutes * MinShare ? BatteryUse.Light
            : s.Sound >= s.Minutes * MinShare ? BatteryUse.Sound
            : null;

    // 0 = the last 5%, 10 = full.
    private static int GetLevel(int percent) => Math.Clamp(percent / 10, 0, 10);

    /// <summary>Minutes per 10% for this kind of use, null if never measured.</summary>
    public static double? Rate(PadHistory h, BatteryUse use) => Mean(h.Battery.Where(s => s.Use == use));

    private static double? Mean(IEnumerable<BatteryStep> steps) =>
        steps.TakeLast(Used).Select(s => s.Minutes).DefaultIfEmpty(double.NaN).Average() is var m && double.IsNaN(m)
            ? null
            : m;

    /// <summary>Hours on a full battery.</summary>
    public static double? Full(PadHistory h, BatteryUse use) => Rate(h, use) * 10 / 60;

    /// <summary>Remaining hours. Not exact if only other kinds of use have been measured.</summary>
    public static (double Hours, bool Exact)? Left(PadHistory h, int percent, BatteryUse use)
    {
        var own = Rate(h, use);
        if ((own ?? Mean(h.Battery)) is not { } rate) return null;

        // Assume half of the step if the exact level is unknown.
        var rest = h.Now is { FromStart: true } now && now.Percent == percent
            ? Math.Clamp(1 - now.Minutes / rate, 0.1, 1)
            : 0.5;
        return ((Math.Min(GetLevel(percent), 9) + rest) * rate / 60, own != null);
    }
}
