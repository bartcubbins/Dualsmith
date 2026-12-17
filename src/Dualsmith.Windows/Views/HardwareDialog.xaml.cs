// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>
/// Stick calibration stored in the controller: corners, edges, check and permanent save. Cancelling before the check
/// restores the previous calibration. The page passes the input to the view model.
/// </summary>
public sealed partial class HardwareDialog : StepDialog
{
    // A new stick that was never calibrated may not reach the expected edge, so the user can continue after this time
    // without full rings.
    private static readonly TimeSpan LongEnough = TimeSpan.FromSeconds(12);

    private readonly HardwareCalibrationViewModel _vm;
    private readonly bool _center, _range;
    private (HardwareStage, int Corner, bool Writes)? _shown;

    public HardwareDialog(DeviceContext pad, HardwareCalibrationViewModel vm, bool center, bool range) : base(pad)
    {
        _vm = vm;
        _center = center;
        _range = range;
        InitializeComponent();
        Steps = string.Join(
            ',',
            center ? "calibration.Center" : "",
            range ? "calibration.Edges" : "",
            "common.Check",
            "calibration.Saving");
    }

    private int LastStage => (_center ? 1 : 0) + (_range ? 1 : 0) + 1;

    protected override bool CanGoOn => !_vm.IsBusy && (_vm.IsStepDone || SinceShown > LongEnough);

    protected override bool AdvancesAutomatically => _vm.AdvancesAutomatically;

    protected override bool MayClose => !(_vm.IsBusy && _vm.Stage == HardwareStage.Write);

    protected override void StartStep() => _ = _vm.Start(_center, _range);

    protected override void Confirm()
    {
        if (_vm.Stage is HardwareStage.Saved or HardwareStage.Failed)
        {
            Hide();
        }
        else
        {
            _ = _vm.Continue();
        }
    }

    protected override void RunSecondary()
    {
        if (_vm.IsBusy) return;

        if (_vm.Stage == HardwareStage.Center)
        {
            _ = _vm.QuickCenter();
        }
        else if (_vm.Stage == HardwareStage.Check)
        {
            _ = _vm.Start(_center, _range);
        }
    }

    protected override void Cancel()
    {
        if (_vm.Stage is HardwareStage.Write or HardwareStage.Saved)
        {
            _vm.ConfirmSave();
        }
        else
        {
            _ = _vm.Undo();
        }
    }

    protected override void Draw(InputState s)
    {
        var asks = _vm.Stage == HardwareStage.Center;
        LeftStick.Goal = asks ? _vm.LeftCorner.Goal : null;
        RightStick.Goal = asks ? _vm.RightCorner.Goal : null;
        var rings = _vm.Stage is HardwareStage.Range or HardwareStage.Check;
        LeftStick.Update(StickProcessor.Normalize(s.LeftX, s.LeftY), gate: rings ? _vm.LeftEdge : null);
        RightStick.Update(StickProcessor.Normalize(s.RightX, s.RightY), gate: rings ? _vm.RightEdge : null);
    }

    protected override void Refresh()
    {
        var now = (_vm.Stage, _vm.Corner, _vm.IsBusy && _vm.Stage == HardwareStage.Write);
        if (_shown != now)
        {
            _shown = now;
            Show(now.Item3);
        }

        switch (_vm.Stage)
        {
            case HardwareStage.Center:
                ShowCorner(Sticks.LeftState, _vm.LeftCorner);
                ShowCorner(Sticks.RightState, _vm.RightCorner);
                var pushed = _vm.LeftCorner.Stage != CornerStage.Push && _vm.RightCorner.Stage != CornerStage.Push;
                ShowTitle(pushed ? Loc.T("calibration.NowLetGoOfBothSticks") : CornerTitle);
                break;
            case HardwareStage.Range:
                CalibrationDialog.ShowCoverage(Sticks.LeftState, _vm.LeftEdge);
                CalibrationDialog.ShowCoverage(Sticks.RightState, _vm.RightEdge);
                ShowTitle(Loc.T(_vm.IsStepDone
                    ? "calibration.NowLetGoOfBothSticks"
                    : "calibration.RotateBothSticksAlongTheVery"));
                break;
            case HardwareStage.Check:
                ShowError(Sticks.LeftState, _vm.LeftEdge);
                ShowError(Sticks.RightState, _vm.RightEdge);
                break;
        }
    }

    private string CornerTitle => Loc.F("calibration.CornerOf4PushBothSticks", _vm.Corner + 1, Loc.T(_vm.CornerName));

    private void Show(bool writes)
    {
        switch (_vm.Stage)
        {
            case HardwareStage.Center:
                ShowStep(0, CornerTitle, "calibration.WhenTheSticksHaveReturnedTo", "calibration.Next",
                    _vm.Corner == 0 ? "calibration.Quick" : "");
                break;
            case HardwareStage.Range:
                ShowStep(
                    _center ? 1 : 0,
                    "calibration.RotateBothSticksAlongTheVery",
                    "calibration.UntilTheRingsAreFull",
                    "calibration.Next");
                break;
            case HardwareStage.Check:
                ShowStep(
                    LastStage - 1,
                    "calibration.CheckTheSticks",
                    "calibration.TheDotStandsInTheCenter",
                    "calibration.Next",
                    "calibration.OnceMore",
                    "calibration.PutItBack");
                break;
            case HardwareStage.Write when writes:
                ShowStep(LastStage, "calibration.WritingDontUnplugTheCable", "", "", leave: "");
                break;
            case HardwareStage.Write:
                foreach (var state in new[] { Sticks.LeftState, Sticks.RightState })
                {
                    ShowHint(state, "", false);
                }

                ShowStep(
                    LastStage,
                    "calibration.WriteTheCalibrationIntoTheControllers",
                    "calibration.TheCurrentValuesWillBecomePermanent",
                    "calibration.Write",
                    leave: "calibration.KeepUntilItIsOff",
                    byCross: false);
                break;
            case HardwareStage.Saved:
                ShowStep(
                    LastStage,
                    "calibration.CalibrationIsSavedInTheController",
                    "calibration.WorksEverywhere",
                    "calibration.Done",
                    leave: "");
                break;
            case HardwareStage.Failed:
                ShowStep(-1, "calibration.ItDidntWork", _vm.Status.Message, "calibration.Done", leave: "");
                break;
            default: ShowStep(0, "calibration.Preparing", "", ""); break;
        }
    }

    private static void ShowCorner(TextBlock state, CornerWatch corner) => ShowHint(state,
        Loc.T(corner.Stage switch
        {
            CornerStage.Push => corner.IsWrongWay ? "calibration.NotThatWay" : "calibration.PushIt",
            CornerStage.LetGo => "calibration.NowLetGo",
            _ => "calibration.Done"
        }),
        corner.Stage == CornerStage.Done);

    private static void ShowError(TextBlock state, CircularityMeter edge) =>
        ShowHint(
            state,
            $"{Loc.T("calibration.CircleError")} {(edge.Visited < 60 ? "-" : $"{edge.AverageErrorPercent:0.0}%")}",
            edge.Visited >= 60);
}
