// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Views;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.ViewModels;

namespace Dualsmith.Droid;

/// <summary>Trigger range calibration.</summary>
/// <param name="works">Whether games receive the result.</param>
internal sealed class TriggerSheet(SoftwareCalibrationViewModel owner, Func<bool> works) : StepSheet(3)
{
    private readonly TriggerCalibrationViewModel _vm = owner.Triggers;
    private readonly PressColumn _left = new(), _right = new();
    private Pair? _pair;
    private TriggerStage? _shown;

    private Pair Triggers => _pair ??= new Pair("L2", _left, "R2", _right);

    protected override View Picture => Triggers.View;

    protected override bool CanGoOn => _vm.CanGoOn;

    protected override bool AdvancesAutomatically => _vm.AdvancesAutomatically;

    protected override void StartStep() => _vm.Start();

    protected override void Confirm()
    {
        if (_vm.Stage == TriggerStage.Result)
        {
            Close();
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
            _left.Update(owner.L2.Pressed, 0);
            _right.Update(owner.R2.Pressed, 0);
            return;
        }

        var left = _vm.Depth(false);
        var right = _vm.Depth(true);
        var pressing = _vm.Stage == TriggerStage.Pressed;
        _left.Update(left.Now, pressing ? left.Deepest : 0);
        _right.Update(right.Now, pressing ? right.Deepest : 0);
    }

    protected override void Refresh()
    {
        if (_shown != _vm.Stage)
        {
            _shown = _vm.Stage;
            ShowStage(_vm.Stage);
        }

        if (_vm.Stage == TriggerStage.Released)
        {
            var found = _vm.CanGoOn;
            foreach (var state in new[] { Triggers.LeftState, Triggers.RightState })
            {
                ShowHint(state,
                    Loc.T(found ? "calibration.TheStartIsFound" : "calibration.DontTouchTheTriggers"), found);
            }
        }
        else if (_vm.Stage == TriggerStage.Pressed)
        {
            foreach (var (state, done) in new[]
            {
                (Triggers.LeftState, _vm.IsDone(false)), (Triggers.RightState, _vm.IsDone(true))
            })
            {
                ShowHint(state, Loc.T(done ? "calibration.Done" : "calibration.PressAndLetGo"), done);
            }
        }
    }

    private void ShowStage(TriggerStage stage)
    {
        switch (stage)
        {
            case TriggerStage.Pressed:
                ShowStep(1, "calibration.PressBothTriggers", "calibration.TheDeepestPressCounts", "calibration.Next");
                break;
            case TriggerStage.Result:
                ShowStep(
                    2,
                    "calibration.TheTriggersAreCalibrated",
                    Result("calibration.PressThemToCheck", works()),
                    "calibration.Done",
                    "calibration.OnceMore");
                ShowHint(Triggers.LeftState, owner.L2.Travel, true);
                ShowHint(Triggers.RightState, owner.R2.Travel, true);
                break;
            default:
                ShowStep(
                    0, "calibration.LetGoOfBothTriggers", "calibration.HoldItWithoutTheTriggers", "calibration.Next");
                break;
        }
    }
}
