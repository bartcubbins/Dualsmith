// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.History;

/// <summary>What drains the battery.</summary>
public enum BatteryUse { Plain, Light, Sound }

/// <summary>Time in which the battery lost 10%.</summary>
public sealed record BatteryStep(DateTime At, BatteryUse Use, double Minutes);

/// <summary>Average resting position of the sticks on one day, -1..1.</summary>
/// <param name="Count">Number of measurements.</param>
public sealed record StickDay(DateOnly Day, int Count, double LeftX, double LeftY, double RightX, double RightY)
{
    /// <summary>Distance from the centre in percent of the travel.</summary>
    public double Left => Math.Sqrt(LeftX * LeftX + LeftY * LeftY) * 100;
    public double Right => Math.Sqrt(RightX * RightX + RightY * RightY) * 100;
}

/// <summary>Battery step in progress. Continues after a break unless the controller was charged.</summary>
/// <param name="Percent">Battery level reported by the controller, in steps of 10%.</param>
/// <param name="FromStart">The beginning of the step was observed. Only then is its duration meaningful.</param>
public sealed record OpenStep(int Percent, bool FromStart, double Plain, double Light, double Sound, DateTime Seen)
{
    public double Minutes => Plain + Light + Sound;
}

/// <summary>
/// Long-term statistics of a controller. Lists are replaced and never modified, because several threads read them.
/// </summary>
public sealed class PadHistory
{
    public List<BatteryStep> Battery { get; set; } = [];
    public OpenStep? Now { get; set; }
    public List<StickDay> Sticks { get; set; } = [];
}
