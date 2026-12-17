// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.ViewModels;

namespace Dualsmith.Views;

/// <summary>Trigger range calibration. The page passes the input to the view model.</summary>
public sealed partial class TriggerDialog : StepDialog
{
    private readonly SoftwareCalibrationViewModel _owner;
    private readonly TriggerCalibrationViewModel _vm;
    private TriggerStage? _shown;

    public TriggerDialog(DeviceContext pad, SoftwareCalibrationViewModel vm) : base(pad)
    {
        _owner = vm;
        _vm = vm.Triggers;
        InitializeComponent();
    }

    protected override bool CanGoOn => _vm.CanGoOn;

    protected override bool AdvancesAutomatically => _vm.AdvancesAutomatically;

    protected override void StartStep() => _vm.Start();

    protected override void Confirm()
    {
        if (_vm.Stage == TriggerStage.Result)
        {
            Hide();
        }
        else
        {
            _vm.Continue();
        }
    }

    protected override void RunSecondary() => _vm.Start();

    protected override void Cancel() => _vm.Cancel();

    protected override void Draw(InputState s)
    {
        if (_vm.Stage == TriggerStage.Result)
        {
            Left.Update(_owner.L2.Pressed);
            Right.Update(_owner.R2.Pressed);
            return;
        }

        var left = _vm.Depth(false);
        var right = _vm.Depth(true);
        var pressing = _vm.Stage == TriggerStage.Pressed;
        Left.Update(left.Now, pressing ? left.Deepest : 0);
        Right.Update(right.Now, pressing ? right.Deepest : 0);
    }

    protected override void Refresh()
    {
        if (_shown != _vm.Stage)
        {
            _shown = _vm.Stage;
            switch (_vm.Stage)
            {
                case TriggerStage.Pressed:
                    ShowStep(
                        1, "calibration.PressBothTriggers", "calibration.TheDeepestPressCounts", "calibration.Next");
                    break;
                case TriggerStage.Result:
                    ShowStep(
                        2,
                        "calibration.TheTriggersAreCalibrated",
                        CalibrationDialog.Result("calibration.PressThemToCheck", CalibrationPage.GetStatus(Pad)),
                        "calibration.Done",
                        "calibration.OnceMore",
                        "");
                    ShowHint(Pair.LeftState, _owner.L2.Travel, true);
                    ShowHint(Pair.RightState, _owner.R2.Travel, true);
                    break;
                default:
                    ShowStep(
                        0,
                        "calibration.LetGoOfBothTriggers",
                        "calibration.HoldItWithoutTheTriggers",
                        "calibration.Next");
                    break;
            }
        }

        if (_vm.Stage == TriggerStage.Released)
        {
            var found = _vm.CanGoOn;
            foreach (var state in new[] { Pair.LeftState, Pair.RightState })
            {
                ShowHint(state,
                    Loc.T(found ? "calibration.TheStartIsFound" : "calibration.DontTouchTheTriggers"), found);
            }
        }
        else if (_vm.Stage == TriggerStage.Pressed)
        {
            ShowHint(
                Pair.LeftState,
                Loc.T(_vm.IsDone(false) ? "calibration.Done" : "calibration.PressAndLetGo"),
                _vm.IsDone(false));
            ShowHint(
                Pair.RightState,
                Loc.T(_vm.IsDone(true) ? "calibration.Done" : "calibration.PressAndLetGo"),
                _vm.IsDone(true));
        }
    }
}
