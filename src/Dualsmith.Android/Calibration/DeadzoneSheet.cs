// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Android.Views;
using Dualsmith.Core;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.ViewModels;

namespace Dualsmith.Droid;

/// <summary>Dead zone of the sticks, measured automatically or set with sliders.</summary>
/// <param name="works">Whether games receive the result.</param>
internal sealed class DeadzoneSheet(SoftwareCalibrationViewModel owner, Func<bool> works) : StepSheet(2)
{
    // In manual mode the plot is scaled to the largest dead zone, otherwise small ones would be hard to see.
    private const double Zoom = 1 / DeadzoneCalibrationViewModel.Limit;

    private readonly DeadzoneCalibrationViewModel _vm = owner.Deadzones;
    private readonly StickPlot _left = new(), _right = new();
    private readonly View _leftSlider = Slider(owner.Deadzones.ManualLeft);
    private readonly View _rightSlider = Slider(owner.Deadzones.ManualRight);
    private Pair? _pair;
    private DeadzoneStage? _shown;

    private Pair Sticks => _pair ??= new Pair(
        "common.LeftStick", _left, "common.RightStick", _right, (_leftSlider, _rightSlider));

    private static View Slider(Setting<double> zone) => Ui.Slider(
        "calibration.DeadZone",
        0,
        DeadzoneCalibrationViewModel.Limit,
        DeadzoneCalibrationViewModel.Step,
        zone,
        Exact);

    protected override View Picture => Sticks.View;

    protected override bool CanGoOn => _vm.CanGoOn;

    protected override bool AdvancesAutomatically => _vm.AdvancesAutomatically;

    protected override void StartStep() => _vm.Start();

    protected override void Confirm()
    {
        var isLast = _vm.Stage is DeadzoneStage.Result or DeadzoneStage.Manual;
        _vm.Continue();

        if (isLast)
        {
            Close();
        }
    }

    /// <summary>Switches between automatic and manual mode, or restarts after the result.</summary>
    protected override void RunSecondary()
    {
        if (_vm.Stage == DeadzoneStage.Release)
        {
            _vm.StartManual();
        }
        else
        {
            _vm.Start();
        }
    }

    protected override void Cancel() => _vm.Cancel();

    protected override void Draw(InputState s)
    {
        _vm.SetHeld(s.Buttons, Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
        Sticks.Choose(_vm.Stage == DeadzoneStage.Manual ? _vm.Chosen : null);
        One(_left, Sticks.LeftState, s.LeftX, s.LeftY, owner.Left.Model, _vm.Left, _vm.ManualLeft.Value);
        One(_right, Sticks.RightState, s.RightX, s.RightY, owner.Right.Model, _vm.Right, _vm.ManualRight.Value);
    }

    // The dead zone circle grows with every measurement. The final one is the result.
    private void One(
        StickPlot plot, TextView state, byte x, byte y, StickSettings stick, ReleaseWatch watch, double byHand)
    {
        var tilt = StickProcessor.Calibrate(x, y, stick);
        var far = Math.Sqrt(tilt.x * tilt.x + tilt.y * tilt.y);

        if (_vm.Stage == DeadzoneStage.Manual)
        {
            // Clamp to the edge of the picture.
            var fit = Zoom / Math.Max(1, far * Zoom);
            plot.Update((tilt.x * fit, tilt.y * fit), null, byHand * Zoom);
            var isHidden = far <= byHand;
            ShowHint(
                state,
                Loc.F(isHidden ? "calibration.TiltIsHidden" : "calibration.TiltIs", Exact(Math.Min(1, far))),
                isHidden);
        }
        else if (_vm.Stage == DeadzoneStage.Result)
        {
            plot.Update(StickProcessor.Process(x, y, stick), tilt, stick.InnerDeadzone);
        }
        else
        {
            plot.Update(tilt, null, watch.Seen == 0 ? 0 : DeadzoneCalibrationViewModel.For(watch));
            ShowHint(
                state,
                watch.IsDone ? Loc.T("calibration.Done")
                    : watch.IsAway ? Loc.T("calibration.NowLetGo")
                    : Loc.F("calibration.SidesLeft", watch.Left),
                watch.IsDone);
        }
    }

    protected override void Refresh()
    {
        if (_shown == _vm.Stage) return;

        _shown = _vm.Stage;
        var byHand = _vm.Stage == DeadzoneStage.Manual;
        _left.IsPrecise = _right.IsPrecise = byHand;
        _leftSlider.Visible(byHand);
        _rightSlider.Visible(byHand);

        if (byHand)
        {
            ShowStep(
                1,
                "calibration.ChooseTheDeadZone",
                "calibration.CoverTheDot",
                "calibration.Done",
                "calibration.Automatically");
        }
        else if (_vm.Stage == DeadzoneStage.Result)
        {
            ShowStep(
                1,
                "calibration.TheDeadZoneIsSet",
                Result("calibration.LetGoToCheck", works()),
                "calibration.Done",
                "calibration.OnceMore");
            ShowHint(Sticks.LeftState, Changed(_vm.Before.Left, owner.Left.Model), true);
            ShowHint(Sticks.RightState, Changed(_vm.Before.Right, owner.Right.Model), true);
        }
        else
        {
            ShowStep(
                0,
                "calibration.PushBothSticksAndLetGo",
                "calibration.ToEverySide",
                "calibration.Next",
                "calibration.ByHand");
        }
    }

    private static string Exact(double v) => $"{v * 100:0.#}%";

    private static string Changed(double before, StickSettings now) =>
        $"{Loc.TitleWithColon("calibration.DeadZone")}{Exact(before)} → {Exact(now.InnerDeadzone)}";
}
