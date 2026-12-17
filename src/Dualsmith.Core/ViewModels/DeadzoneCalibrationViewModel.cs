// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;

namespace Dualsmith.ViewModels;

public enum DeadzoneStage { Idle, Release, Result, Manual }

/// <summary>
/// Determines the smallest dead zone that covers the resting offset, or lets the user set it manually.
/// </summary>
public sealed class DeadzoneCalibrationViewModel
{
    /// <summary>Largest dead zone that can be set manually.</summary>
    public const double Limit = 0.5;
    public const double Step = 0.005;

    private const double Min = 0.02, Max = 0.45;

    private readonly StickSettings _left, _right;
    private readonly Action<double, double, bool> _apply;

    private readonly Lock _feeding = new();
    private readonly DpadKeys _keys = new();

    public DeadzoneStage Stage { get; private set; }
    public ReleaseWatch Left { get; } = new();
    public ReleaseWatch Right { get; } = new();

    /// <summary>Previous dead zones.</summary>
    public (double Left, double Right) Before { get; private set; }

    /// <summary>Manual dead zones, used after <see cref="Continue"/>.</summary>
    public Setting<double> ManualLeft { get; }
    public Setting<double> ManualRight { get; }

    /// <summary>Stick adjusted by the D-pad, 0 = left, 1 = right.</summary>
    public int Chosen { get; private set; }

    /// <param name="apply">
    /// Receives the dead zones of the left and right stick, and whether they were set manually. Nothing is changed
    /// before that.
    /// </param>
    public DeadzoneCalibrationViewModel(StickSettings left, StickSettings right, Action<double, double, bool> apply)
    {
        _left = left;
        _right = right;
        _apply = apply;
        var l = 0d;
        var r = 0d;

        ManualLeft = new Setting<double>(() => l, v => l = v, () => Choose(0));
        ManualRight = new Setting<double>(() => r, v => r = v, () => Choose(1));
    }

    public bool CanGoOn => Stage != DeadzoneStage.Release || (Left.IsDone && Right.IsDone);

    /// <summary>Both sticks have returned from every direction, so the result can be shown.</summary>
    public bool AdvancesAutomatically => Stage == DeadzoneStage.Release && CanGoOn;

    /// <summary>Slightly larger than the largest resting offset, rounded to whole percent.</summary>
    public static double For(ReleaseWatch watch) =>
        Math.Clamp(Math.Ceiling((watch.Farthest * 1.15 + 0.01) * 100 - 1e-6) / 100, Min, Max);

    public void Start()
    {
        using var hold = _feeding.EnterScope();
        Left.Reset();
        Right.Reset();
        Before = (_left.InnerDeadzone, _right.InnerDeadzone);
        Stage = DeadzoneStage.Release;
    }

    /// <summary>Starts from the current dead zones.</summary>
    public void StartManual()
    {
        Before = (_left.InnerDeadzone, _right.InnerDeadzone);
        (ManualLeft.Value, ManualRight.Value) = Before;
        Choose(0);
        _keys.Start();
        Stage = DeadzoneStage.Manual;
    }

    public void Choose(int stick) => Chosen = stick;

    /// <summary>L1 and R1 select the stick, up and down change its dead zone.</summary>
    /// <param name="time">Current time in seconds.</param>
    public void SetHeld(Buttons held, double time)
    {
        if (Stage != DeadzoneStage.Manual) return;

        var (fresh, _, down) = _keys.GetSteps(held, time);

        if ((fresh & Buttons.L1) != 0)
        {
            Choose(0);
        }

        if ((fresh & Buttons.R1) != 0)
        {
            Choose(1);
        }

        Nudge(-down);
    }

    /// <summary>Changes the dead zone of the selected stick by a number of steps.</summary>
    public void Nudge(int steps)
    {
        if (Stage != DeadzoneStage.Manual || steps == 0) return;

        var zone = Chosen == 0 ? ManualLeft : ManualRight;
        zone.Value = Math.Clamp(Math.Round(zone.Value + steps * Step, 3), 0, Limit);
    }

    public void Cancel() => Stage = DeadzoneStage.Idle;

    public void Continue()
    {
        if (Stage == DeadzoneStage.Manual)
        {
            _apply(ManualLeft.Value, ManualRight.Value, true);
        }

        if (Stage != DeadzoneStage.Release || !CanGoOn) return;

        Stage = DeadzoneStage.Result;
        _apply(For(Left), For(Right), false);
    }

    /// <summary>Called on the input thread for every report.</summary>
    public void Feed(InputState s)
    {
        using var hold = _feeding.EnterScope();
        if (Stage != DeadzoneStage.Release) return;

        var l = StickProcessor.Calibrate(s.LeftX, s.LeftY, _left);
        var r = StickProcessor.Calibrate(s.RightX, s.RightY, _right);
        Left.Feed(l.x, l.y);
        Right.Feed(r.x, r.y);
    }
}
