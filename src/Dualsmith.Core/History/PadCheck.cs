// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.History;

public enum CheckResult { Waiting, Good, Fair, Bad }

/// <summary>Tracks which parts of the controller have been tested.</summary>
public sealed class PadCheck(bool edge)
{
    // Nearly all directions.
    private const int EnoughSectors = CircularityMeter.Sectors - 3;

    public static readonly (Buttons Button, string Name)[] Standard =
    [
        (Buttons.Cross, "✕"), (Buttons.Circle, "○"), (Buttons.Square, ButtonSigns.Square), (Buttons.Triangle, "△"),
        (Buttons.DPadUp, "D-pad ↑"), (Buttons.DPadDown, "D-pad ↓"), (Buttons.DPadLeft, "D-pad ←"),
        (Buttons.DPadRight, "D-pad →"),
        (Buttons.L1, "L1"), (Buttons.R1, "R1"), (Buttons.L2, "L2"), (Buttons.R2, "R2"), (Buttons.L3, "L3"),
        (Buttons.R3, "R3"),
        (Buttons.Create, "Create"), (Buttons.Options, "Options"), (Buttons.PS, "PS"), (Buttons.Touchpad, "Touchpad"),
        (Buttons.Mute, "Mute"),
    ];

    private static readonly (Buttons, string)[] OnlyEdge =
    [
        (Buttons.LeftFn, "Fn L"), (Buttons.RightFn, "Fn R"), (Buttons.LeftPaddle, "LB"), (Buttons.RightPaddle, "RB")
    ];

    private readonly (Buttons Button, string Name)[] _buttons = edge ? [.. Standard, .. OnlyEdge] : Standard;

    /// <summary>Buttons of this controller.</summary>
    public (Buttons Button, string Name)[] All => _buttons;
    public Buttons Seen { get; private set; }
    public CircularityMeter LeftGate { get; } = new();
    public CircularityMeter RightGate { get; } = new();

    private int _l2, _r2;

    /// <summary>Called on the input thread.</summary>
    public void Feed(InputState s)
    {
        Seen |= s.Buttons;
        _l2 = Math.Max(_l2, s.L2);
        _r2 = Math.Max(_r2, s.R2);
        var l = StickProcessor.Normalize(s.LeftX, s.LeftY);
        var r = StickProcessor.Normalize(s.RightX, s.RightY);

        LeftGate.Feed(l.x, l.y);
        RightGate.Feed(r.x, r.y);
    }

    public (int Seen, int All, string[] Missing) Pressed
    {
        get
        {
            var missing = _buttons.Where(b => (Seen & b.Button) == 0).Select(b => b.Name).ToArray();
            return (_buttons.Length - missing.Length, _buttons.Length, missing);
        }
    }

    /// <summary>Maximum travel of each trigger, 0..1.</summary>
    public (double L2, double R2) Triggers => (_l2 / 255.0, _r2 / 255.0);

    /// <summary>
    /// A trigger that does not reach the end looks the same as one that was not pulled, unless it came close.
    /// </summary>
    public CheckResult TriggersResult => Math.Min(_l2, _r2) switch
    {
        >= 250 => CheckResult.Good,
        >= 225 => CheckResult.Fair,
        _ => CheckResult.Waiting
    };

    /// <summary>Circularity error in percent, null until the stick made a full turn.</summary>
    public (double? Left, double? Right) Circles => (Circle(LeftGate), Circle(RightGate));

    private static double? Circle(CircularityMeter m) => m.Visited >= EnoughSectors ? m.AverageErrorPercent : null;

    public CheckResult CirclesResult =>
        Circles is ({ } l, { } r) ? GetResult(Math.Max(l, r), 12, 18) : CheckResult.Waiting;

    /// <param name="drift">Distance of the worse stick from the centre at rest, in percent.</param>
    public static CheckResult Center(double? drift) => drift is { } d ? GetResult(d, 4, 10) : CheckResult.Waiting;

    /// <param name="bias">Angular rate at rest, null if it was never measured.</param>
    public static CheckResult Gyroscope(Vector3? bias) =>
        bias is { } b ? GetResult(b.Length(), 3, 8) : CheckResult.Waiting;

    /// <param name="speed">
    /// Remaining rate at rest after correction, in degrees per second. 0.1 results in six degrees per minute.
    /// </param>
    public static CheckResult Drift(double? speed) => speed is { } s ? GetResult(s, 0.1, 0.5) : CheckResult.Waiting;

    private static CheckResult GetResult(double value, double good, double fair) =>
        value <= good ? CheckResult.Good
            : value <= fair ? CheckResult.Fair
            : CheckResult.Bad;
}
