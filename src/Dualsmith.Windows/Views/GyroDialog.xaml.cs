// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.History;
using Dualsmith.ViewModels;

namespace Dualsmith.Views;

/// <summary>
/// Gyroscope calibration. Continues automatically, because pressing a button would move the controller.
/// </summary>
public sealed partial class GyroDialog : StepDialog
{
    private readonly MotionTracker _motion = new();
    private readonly Pad3DView _model = new() { Height = 246 };
    private readonly string _explained = Loc.T("gyro.MeasuredWhileItLies");
    private GyroStage? _shown;

    private GyroCalibrationViewModel Vm { get; }

    public GyroDialog(DeviceContext pad, GyroCalibrationViewModel vm) : base(pad)
    {
        Vm = vm;
        InitializeComponent();
        // Not loaded automatically inside a guide.
        Bindings.Update();
    }

    protected override void StartStep() => Vm.Start();

    protected override void Shown() => Place.Child = _model;

    protected override void Feed(DualSenseDevice device, InputState s) => _motion.Feed(s, device.Imu);

    protected override void Draw(InputState s) => _model.Update(Pad, s, _motion.Relative);

    protected override void Confirm() => Hide();

    protected override void RunSecondary() => Vm.Start();

    protected override void Cancel()
    {
        if (Vm.IsMeasuring)
        {
            Vm.Cancel();
        }

        // The orientation has changed.
        Vm.Recenter();
    }

    protected override void Refresh()
    {
        Vm.Update();
        Bar.Value = Vm.Progress;

        if (_shown != Vm.Stage)
        {
            ShowStage(Vm.Stage);
        }

        if (_shown == GyroStage.Result && Vm.Drift != CheckResult.Waiting)
        {
            ShowNote(_explained);
        }
    }

    private void ShowStage(GyroStage stage)
    {
        _shown = stage;
        var isDone = stage == GyroStage.Result;
        // Hidden, but still taking up space.
        (Bar.Opacity, Result.Opacity) = isDone ? (0, Vm.Failed ? 0 : 1) : (1, 0);
        var (title, note) = stage switch
        {
            GyroStage.Hold => ("gyro.DontTouchIt", "gyro.ThreeSeconds"),
            GyroStage.Result when Vm.Failed => ("gyro.DidNotWork", "gyro.TheErrorIsTooBig"),
            GyroStage.Result => ("gyro.Done", "gyro.LeaveItToSeeTheResult"),
            _ => ("gyro.PutItDown", "gyro.StartsByItself"),
        };

        if (isDone)
        {
            ShowStep(2, title, note, "calibration.Done", "calibration.OnceMore", "");
        }
        else
        {
            ShowStep((int)stage, title, note, "");
        }
    }
}
