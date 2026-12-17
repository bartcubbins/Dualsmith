// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Globalization;
using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>
/// Manual centre calibration. The D-pad moves the centre, L1 and R1 select the stick. Arrows are provided for the
/// mouse.
/// </summary>
public sealed partial class CenterDialog : StepDialog
{
    // The edge of the plot is the largest possible centre offset.
    private const double Zoom = 1 / CenterCalibrationViewModel.Limit;

    private readonly CenterCalibrationViewModel _vm;
    private readonly StickPlot[] _plots;
    private bool _isShown;

    public CenterDialog(DeviceContext pad, SoftwareCalibrationViewModel vm) : base(pad)
    {
        _vm = vm.Centers;
        InitializeComponent();
        _plots = [LeftStick, RightStick];
        // Reserves one line.
        Sticks.LeftState.MinHeight = Sticks.RightState.MinHeight = 20;
        Sticks.Chosen += _vm.Choose;
    }

    private void Move(object sender, RoutedEventArgs e)
    {
        var way = ((string)((FrameworkElement)sender).Tag)
            .Split(' ')
            .Select(n => int.Parse(n, CultureInfo.InvariantCulture))
            .ToArray();
        _vm.Choose(way[0]);
        _vm.Move(way[0], way[1], way[2]);
    }

    protected override void StartStep() => _vm.Start();

    protected override void Confirm()
    {
        _vm.Finish();
        Hide();
    }

    protected override void RunSecondary() => _vm.UseRestPosition();

    protected override void Cancel() => _vm.Cancel();

    protected override void Draw(InputState s)
    {
        for (var i = 0; i < _plots.Length; i++)
        {
            var (x, y) = _vm.GetTilt(i, s);
            // Clamp to the edge of the picture.
            var fit = Zoom / Math.Max(1, Math.Sqrt(x * x + y * y) * Zoom);
            var zone = (i == 0 ? Pad.Shown.LeftStick : Pad.Shown.RightStick).InnerDeadzone;
            _plots[i].Update((x * fit, y * fit), null, Math.Min(1, zone * Zoom));
        }
    }

    protected override void Refresh()
    {
        if (!_isShown)
        {
            _isShown = true;
            ShowStep(
                -1,
                "calibration.PutTheDotInTheMiddle",
                "calibration.DpadMovesTheDot",
                "calibration.Done",
                "calibration.AsTheyStandNow");
        }

        var s = Pad.Device.State;
        _vm.SetHeld(
            App.Window is { IsInFront: true } ? s.Buttons : Buttons.None,
            Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
        Sticks.Choose(_vm.Chosen);
        ShowOffset(Sticks.LeftState, _vm.GetTilt(0, s));
        ShowOffset(Sticks.RightState, _vm.GetTilt(1, s));
    }

    private static void ShowOffset(TextBlock state, (double X, double Y) tilt)
    {
        // Resolution of the controller.
        const double good = 0.006;

        static string Percent(double v) => (Math.Round(v * 100, 1) + 0.0).ToString("+0.0;-0.0;0.0") + "%";

        ShowHint(
            state,
            Loc.F("calibration.OffTheMiddle", Percent(tilt.X), Percent(tilt.Y)),
            Math.Abs(tilt.X) <= good && Math.Abs(tilt.Y) <= good);
    }
}
