// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Views;
using Dualsmith.Core;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.ViewModels;

namespace Dualsmith.Droid;

/// <summary>Stick calibration. The page passes the reports to the view model.</summary>
/// <param name="works">Whether games receive the result.</param>
internal sealed class StickSheet(SoftwareCalibrationViewModel vm, Func<bool> works) : StepSheet(3)
{
    private readonly StickPlot _left = new(), _right = new();
    private Pair? _pair;
    private CalibrationStep? _shown;

    private Pair Sticks => _pair ??= new Pair("common.LeftStick", _left, "common.RightStick", _right);

    protected override View Picture => Sticks.View;

    protected override bool CanGoOn => vm.CanGoOn;

    protected override bool AdvancesAutomatically => vm.AdvancesAutomatically;

    protected override void StartStep() => vm.StepCommand.Execute(null);

    protected override void Confirm()
    {
        if (vm.Stage == CalibrationStep.Done)
        {
            Close();
        }
        else
        {
            vm.StepCommand.Execute(null);
        }
    }

    protected override void RunSecondary() => vm.StepCommand.Execute(null);

    protected override void Cancel()
    {
        if (vm.IsMeasuring)
        {
            vm.CancelCommand.Execute(null);
        }
    }

    protected override void Draw(InputState s)
    {
        if (vm.Stage == CalibrationStep.Done)
        {
            _left.Update(StickProcessor.Process(s.LeftX, s.LeftY, vm.Left.Model));
            _right.Update(StickProcessor.Process(s.RightX, s.RightY, vm.Right.Model));
            return;
        }

        var turning = vm.Stage == CalibrationStep.Range;
        _left.Update(StickProcessor.Normalize(s.LeftX, s.LeftY), gate: turning ? vm.LeftEdge : null);
        _right.Update(StickProcessor.Normalize(s.RightX, s.RightY), gate: turning ? vm.RightEdge : null);
    }

    protected override void Refresh()
    {
        if (_shown != vm.Stage)
        {
            _shown = vm.Stage;
            ShowStage(vm.Stage);
        }

        if (vm.Stage == CalibrationStep.Center)
        {
            var found = vm.CanGoOn;
            foreach (var state in new[] { Sticks.LeftState, Sticks.RightState })
            {
                ShowHint(state,
                    Loc.T(found ? "calibration.TheCenterIsFound" : "calibration.DontTouchTheSticks"), found);
            }
        }
        else if (vm.Stage == CalibrationStep.Range)
        {
            ShowCoverage(Sticks.LeftState, vm.LeftEdge);
            ShowCoverage(Sticks.RightState, vm.RightEdge);
            ShowTitle(vm.CanGoOn ? "calibration.NowLetGoOfBothSticks" : "calibration.RotateBothSticksAlongTheVery");
        }
    }

    private void ShowStage(CalibrationStep stage)
    {
        switch (stage)
        {
            case CalibrationStep.Range:
                ShowStep(
                    1,
                    "calibration.RotateBothSticksAlongTheVery",
                    "calibration.UntilTheRingsAreFull",
                    "calibration.Next");
                break;
            case CalibrationStep.Done:
                ShowStep(
                    2,
                    "calibration.TheSticksAreCalibrated",
                    Result("calibration.TurnThemToCheck", works()),
                    "calibration.Done",
                    "calibration.OnceMore");
                ShowHint(Sticks.LeftState, Quality(vm.Left), true);
                ShowHint(Sticks.RightState, Quality(vm.Right), true);
                break;
            default:
                ShowStep(0, "calibration.LetGoOfBothSticks", "calibration.HoldItWithoutTouching", "calibration.Next");
                break;
        }
    }

    private static void ShowCoverage(TextView state, CircularityMeter edge)
    {
        var part = SoftwareCalibrationViewModel.GetCoverage(edge);
        ShowHint(state, part >= 1 ? Loc.T("calibration.Done") : $"{Math.Floor(part * 100):0}%", part >= 1);
    }

    /// <summary>Errors of a stick before and after calibration with the selected algorithm.</summary>
    public static string Quality(StickViewModel stick)
    {
        var (before, after) = StickQuality.Compare(stick.Model);
        return stick.Model.Calibration.HasEdge
            ? Loc.F("calibration.BeforeAndAfter", before.Center, after.Center, before.Circle, after.Circle)
            : Loc.F("calibration.CenterBeforeAndAfter", before.Center, after.Center);
    }
}
