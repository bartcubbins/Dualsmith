// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>Software calibration of the sticks. The page passes the input to the view model.</summary>
public sealed partial class CalibrationDialog : StepDialog
{
    private readonly SoftwareCalibrationViewModel _vm;
    private CalibrationStep? _shown;

    public CalibrationDialog(DeviceContext pad, SoftwareCalibrationViewModel vm) : base(pad)
    {
        _vm = vm;
        InitializeComponent();
    }

    protected override bool CanGoOn => _vm.CanGoOn;

    protected override bool AdvancesAutomatically => _vm.AdvancesAutomatically;

    protected override void StartStep() => _vm.StepCommand.Execute(null);

    protected override void Confirm()
    {
        if (_vm.Stage == CalibrationStep.Done)
        {
            Hide();
        }
        else
        {
            _vm.StepCommand.Execute(null);
        }
    }

    protected override void RunSecondary() => _vm.StepCommand.Execute(null);

    protected override void Cancel()
    {
        if (_vm.IsMeasuring)
        {
            _vm.CancelCommand.Execute(null);
        }
    }

    protected override void Draw(InputState s)
    {
        if (_vm.Stage == CalibrationStep.Done)
        {
            LeftStick.Update(StickProcessor.Process(s.LeftX, s.LeftY, Pad.Shown.LeftStick));
            RightStick.Update(StickProcessor.Process(s.RightX, s.RightY, Pad.Shown.RightStick));
            return;
        }

        var turning = _vm.Stage == CalibrationStep.Range;
        LeftStick.Update(StickProcessor.Normalize(s.LeftX, s.LeftY), gate: turning ? _vm.LeftEdge : null);
        RightStick.Update(StickProcessor.Normalize(s.RightX, s.RightY), gate: turning ? _vm.RightEdge : null);
    }

    protected override void Refresh()
    {
        if (_shown != _vm.Stage)
        {
            _shown = _vm.Stage;
            switch (_vm.Stage)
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
                        Result("calibration.TurnThemToCheck", CalibrationPage.GetStatus(Pad)),
                        "calibration.Done",
                        "calibration.OnceMore",
                        "");
                    ShowHint(Sticks.LeftState, CalibrationPage.Quality(_vm.Left), true);
                    ShowHint(Sticks.RightState, CalibrationPage.Quality(_vm.Right), true);
                    break;
                default:
                    ShowStep(
                        0, "calibration.LetGoOfBothSticks", "calibration.HoldItWithoutTouching", "calibration.Next");
                    break;
            }
        }

        if (_vm.Stage == CalibrationStep.Center)
        {
            var found = _vm.CanGoOn;
            foreach (var state in new[] { Sticks.LeftState, Sticks.RightState })
            {
                ShowHint(state,
                    Loc.T(found ? "calibration.TheCenterIsFound" : "calibration.DontTouchTheSticks"), found);
            }
        }
        else if (_vm.Stage == CalibrationStep.Range)
        {
            ShowCoverage(Sticks.LeftState, _vm.LeftEdge);
            ShowCoverage(Sticks.RightState, _vm.RightEdge);
            ShowTitle(Loc.T(_vm.CanGoOn
                ? "calibration.NowLetGoOfBothSticks"
                : "calibration.RotateBothSticksAlongTheVery"));
        }
    }

    /// <summary>Adds a hint if the result does not reach games yet because emulation is off.</summary>
    internal static string Result(string note, SoftwareCalibrationStatus status) =>
        status.Works ? Loc.T(note) : $"{Loc.T(note)} {Loc.T("calibration.GamesGetItWithEmulation")}";

    internal static void ShowCoverage(TextBlock state, CircularityMeter edge)
    {
        var part = SoftwareCalibrationViewModel.GetCoverage(edge);
        ShowHint(state, part >= 1 ? Loc.T("calibration.Done") : $"{Math.Floor(part * 100):0}%", part >= 1);
    }
}
