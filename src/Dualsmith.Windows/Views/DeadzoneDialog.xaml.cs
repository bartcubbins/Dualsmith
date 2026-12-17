// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>
/// Dead zone of the sticks, measured automatically or set with sliders. The page passes the input to the view model.
/// </summary>
public sealed partial class DeadzoneDialog : StepDialog
{
    // In manual mode the plot is scaled to the largest dead zone, otherwise small ones would be hard to see.
    private const double Zoom = 1 / DeadzoneCalibrationViewModel.Limit;

    private DeadzoneStage? _shown;

    private DeadzoneCalibrationViewModel Vm { get; }

    public DeadzoneDialog(DeviceContext pad, SoftwareCalibrationViewModel vm) : base(pad)
    {
        Vm = vm.Deadzones;
        InitializeComponent();
        // Not loaded automatically inside a guide.
        Bindings.Update();
        Sticks.Chosen += Vm.Choose;
    }

    protected override bool CanGoOn => Vm.CanGoOn;

    protected override bool AdvancesAutomatically => Vm.AdvancesAutomatically;

    protected override void StartStep() => Vm.Start();

    protected override void Confirm()
    {
        var isLast = Vm.Stage is DeadzoneStage.Result or DeadzoneStage.Manual;
        Vm.Continue();

        if (isLast)
        {
            Hide();
        }
    }

    /// <summary>Switches between automatic and manual mode, or restarts after the result.</summary>
    protected override void RunSecondary()
    {
        if (Vm.Stage == DeadzoneStage.Release)
        {
            Vm.StartManual();
        }
        else
        {
            Vm.Start();
        }
    }

    protected override void Cancel() => Vm.Cancel();

    protected override void Draw(InputState s)
    {
        One(LeftStick, s.LeftX, s.LeftY, Pad.Shown.LeftStick, Vm.Left, Vm.ManualLeft);
        One(RightStick, s.RightX, s.RightY, Pad.Shown.RightStick, Vm.Right, Vm.ManualRight);
    }

    // The dead zone circle grows with every measurement. The final one is the result.
    private void One(StickPlot plot, byte x, byte y, StickSettings stick, ReleaseWatch watch, Setting<double> manual)
    {
        var tilt = StickProcessor.Calibrate(x, y, stick);
        if (Vm.Stage == DeadzoneStage.Manual)
        {
            // Clamp to the edge of the picture.
            var fit = Zoom / Math.Max(1, Far(tilt) * Zoom);
            plot.Update((tilt.x * fit, tilt.y * fit), null, manual.Value * Zoom);
        }
        else if (Vm.Stage == DeadzoneStage.Result)
        {
            plot.Update(StickProcessor.Process(x, y, stick), tilt, stick.InnerDeadzone);
        }
        else
        {
            plot.Update(tilt, null, watch.Seen == 0 ? 0 : DeadzoneCalibrationViewModel.For(watch));
        }
    }

    protected override void Refresh()
    {
        if (_shown != Vm.Stage)
        {
            ShowStage(Vm.Stage);
        }

        if (Vm.Stage == DeadzoneStage.Manual)
        {
            var s = Pad.Device.State;
            Vm.SetHeld(
                App.Window is { IsInFront: true } ? s.Buttons : Buttons.None,
                Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
            Sticks.Choose(Vm.Chosen);
            ShowTilt(
                Sticks.LeftState, StickProcessor.Calibrate(s.LeftX, s.LeftY, Pad.Shown.LeftStick), Vm.ManualLeft.Value);
            ShowTilt(
                Sticks.RightState,
                StickProcessor.Calibrate(s.RightX, s.RightY, Pad.Shown.RightStick),
                Vm.ManualRight.Value);
        }

        if (Vm.Stage != DeadzoneStage.Release) return;

        ShowReleases(Sticks.LeftState, Vm.Left);
        ShowReleases(Sticks.RightState, Vm.Right);
    }

    private void ShowStage(DeadzoneStage stage)
    {
        _shown = stage;
        var byHand = stage == DeadzoneStage.Manual;
        LeftStick.IsPrecise = RightStick.IsPrecise = byHand;
        Sticks.ShowsBelow = byHand;
        Sticks.Choose(byHand ? Vm.Chosen : null);

        if (byHand)
        {
            ShowStep(
                -1,
                "calibration.ChooseTheDeadZone",
                "calibration.CoverTheDot",
                "calibration.Done",
                "calibration.Automatically");
        }
        else if (stage == DeadzoneStage.Result)
        {
            ShowStep(
                1,
                "calibration.TheDeadZoneIsSet",
                CalibrationDialog.Result("calibration.LetGoToCheck", CalibrationPage.GetStatus(Pad)),
                "calibration.Done",
                "calibration.OnceMore",
                "");
            ShowHint(Sticks.LeftState, Changed(Vm.Before.Left, Pad.Shown.LeftStick), true);
            ShowHint(Sticks.RightState, Changed(Vm.Before.Right, Pad.Shown.RightStick), true);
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

    private static double Far((double x, double y) tilt) => Math.Sqrt(tilt.x * tilt.x + tilt.y * tilt.y);

    private static string Percent(double v) => $"{v * 100:0.#}%";

    private static void ShowTilt(TextBlock state, (double x, double y) tilt, double zone)
    {
        var far = Math.Min(1, Far(tilt));
        ShowHint(state,
            Loc.F(far <= zone ? "calibration.TiltIsHidden" : "calibration.TiltIs", Percent(far)), far <= zone);
    }

    private static string Changed(double before, StickSettings now) =>
        $"{Loc.TitleWithColon("calibration.DeadZone")}{Percent(before)} → {Percent(now.InnerDeadzone)}";

    private static void ShowReleases(TextBlock state, ReleaseWatch watch) =>
        ShowHint(
            state,
            watch.IsDone ? Loc.T("calibration.Done")
                : watch.IsAway ? Loc.T("calibration.NowLetGo")
                : Loc.F("calibration.SidesLeft", watch.Left),
            watch.IsDone);
}
