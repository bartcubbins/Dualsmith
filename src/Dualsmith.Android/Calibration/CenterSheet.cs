// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Android.Views;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.ViewModels;

namespace Dualsmith.Droid;

/// <summary>Manual centre calibration of the sticks, using the arrows on the screen or the D-pad.</summary>
internal sealed class CenterSheet : StepSheet
{
    // The edge of the plot is the largest possible centre offset.
    private const double Zoom = 1 / CenterCalibrationViewModel.Limit;

    // The resolution of the controller.
    private const double Good = 0.006;

    private readonly SoftwareCalibrationViewModel _owner;
    private readonly CenterCalibrationViewModel _vm;
    private readonly StickPlot[] _plots = [new() { IsPrecise = true }, new() { IsPrecise = true }];
    private readonly Pair _sticks;
    private bool _isShown;

    public CenterSheet(SoftwareCalibrationViewModel owner) : base(0)
    {
        _owner = owner;
        _vm = owner.Centers;
        _sticks = new Pair(
            "common.LeftStick", _plots[0], "common.RightStick", _plots[1], (Arrows(0), Arrows(1)));

        for (var i = 0; i < _plots.Length; i++)
        {
            var stick = i;
            _plots[i].Click += (_, _) => _vm.Choose(stick);
        }
    }

    protected override View Picture => _sticks.View;

    private View Arrows(int stick)
    {
        var row = new LinearLayout(Ui.Context) { Orientation = Orientation.Horizontal };
        (int Icon, string Name, int Right, int Down)[] ways =
        [
            (Resource.Drawable.ic_left, "calibration.DotLeft", -1, 0),
            (Resource.Drawable.ic_up, "calibration.DotUp", 0, -1),
            (Resource.Drawable.ic_down, "calibration.DotDown", 0, 1),
            (Resource.Drawable.ic_right, "calibration.DotRight", 1, 0),
        ];

        foreach (var (icon, name, right, down) in ways)
        {
            var b = Ui.Icon(icon, Ui.OnChosen, 40);
            b.SetPadding(Ui.Dp(8), Ui.Dp(8), Ui.Dp(8), Ui.Dp(8));
            b.Background = Ui.Touchable();
            b.ContentDescription = Loc.T(name);
            b.Click += (_, _) =>
            {
                _vm.Choose(stick);
                _vm.Move(stick, right, down);
            };
            row.AddView(b, new LinearLayout.LayoutParams(0, Ui.Dp(48), 1));
        }

        return row;
    }

    protected override void StartStep() => _vm.Start();

    protected override void Confirm()
    {
        _vm.Finish();
        Close();
    }

    protected override void RunSecondary() => _vm.UseRestPosition();

    protected override void Cancel() => _vm.Cancel();

    protected override void Draw(InputState s)
    {
        _vm.SetHeld(s.Buttons, Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
        _sticks.Choose(_vm.Chosen);

        for (var i = 0; i < _plots.Length; i++)
        {
            var (x, y) = _vm.GetTilt(i, s);
            // Clamp to the edge of the picture.
            var fit = Zoom / Math.Max(1, Math.Sqrt(x * x + y * y) * Zoom);
            var zone = (i == 0 ? _owner.Left : _owner.Right).Model.InnerDeadzone;
            _plots[i].Update((x * fit, y * fit), null, Math.Min(1, zone * Zoom));
            ShowHint(
                i == 0 ? _sticks.LeftState : _sticks.RightState,
                Loc.F("calibration.OffTheMiddle", Percent(x), Percent(y)),
                Math.Abs(x) <= Good && Math.Abs(y) <= Good);
        }
    }

    protected override void Refresh()
    {
        if (_isShown) return;

        _isShown = true;
        ShowStep(
            0,
            "calibration.PutTheDotInTheMiddle",
            "calibration.DpadMovesTheDot",
            "calibration.Done",
            "calibration.AsTheyStandNow");
    }

    private static string Percent(double v) => (Math.Round(v * 100, 1) + 0.0).ToString("+0.0;-0.0;0.0") + "%";
}
