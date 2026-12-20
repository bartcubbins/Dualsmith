// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Dualsmith.Views;

/// <summary>Shows all inputs of the controller at once.</summary>
public sealed partial class TesterFree : UserControl
{
    // Tab indexes.
    private const int Sensors = 0, Reports = 3;

    // Preserved while the app runs.
    private static int _tab;

    private readonly DeviceContext _ctx;
    private bool _crossWasPressed, _squareWasPressed;

    private TesterViewModel Vm { get; }
    private bool HasModel { get; } = !AppServices.Settings.Settings.SimpleMode;
    private string AboutTheLog => Loc.F("tester.HowLongEachPressWasHeld", TesterViewModel.BounceMs);

    public bool ShowsReports => _tab == Reports;

    public TesterFree(DeviceContext ctx, TesterViewModel vm)
    {
        _ctx = ctx;
        Vm = vm;
        InitializeComponent();
        Connection.Show(ctx, vm);
        Details.Chosen = _tab;
        Ui.Bind(vm, nameof(vm.L2Stop), () => More.Set("L2", vm.L2Stop));
        Ui.Bind(vm, nameof(vm.R2Stop), () => More.Set("R2", vm.R2Stop));
        Ui.Bind(vm.Turn, nameof(vm.Turn.Value), () =>
        {
            var isTilt = vm.Turn.Value == ModelTurn.Tilt;
            SquareForTilt.Visibility = VisibleIf.Not(isTilt);
            SquareForStick.Visibility = VisibleIf.Not(!isTilt);
        });
    }

    private static bool IsTilt(ModelTurn turn) => turn == ModelTurn.Tilt;

    private static bool IsStick(ModelTurn turn) => turn == ModelTurn.Stick;

    private void TurnByTilt(object sender, RoutedEventArgs e) => SetTurn(sender, ModelTurn.Tilt);

    private void TurnByStick(object sender, RoutedEventArgs e) => SetTurn(sender, ModelTurn.Stick);

    private void SetTurn(object button, ModelTurn by) =>
        Vm.Turn.Value = ((ToggleButton)button).IsChecked == true ? by : ModelTurn.None;

    private void OnResetView(object sender, RoutedEventArgs e) => ResetView();

    public void ResetView()
    {
        Vm.Motion.Recenter();
        Pad.ResetView();
    }

    private void SelectTab(int tab)
    {
        _tab = tab;
        if (tab == Sensors)
        {
            ResetView();
        }
    }

    /// <summary>Draws the animated pictures.</summary>
    public void Draw(InputState s)
    {
        var cross = s.IsPressed(Buttons.Cross);
        var square = s.IsPressed(Buttons.Square);

        if (cross && !_crossWasPressed)
        {
            ResetView();
        }

        if (square && !_squareWasPressed && HasModel)
        {
            Vm.SwitchTurn();
        }

        _crossWasPressed = cross;
        _squareWasPressed = square;
        Pad.Update(
            _ctx,
            s,
            Vm.Turn.Value == ModelTurn.Tilt ? Vm.Motion.Relative : null,
            Vm.Turn.Value == ModelTurn.Stick ? PadOrbit.FromStick(s.LeftX, s.LeftY) : default);
        L2.Value = s.L2 / 255.0;
        R2.Value = s.R2 / 255.0;
        LeftEffect.Update(L2.Value);
        RightEffect.Update(R2.Value);
        LeftStick.Update(Vm.Left(s), gate: Vm.LeftGate);
        RightStick.Update(Vm.Right(s), gate: Vm.RightGate);
    }

    /// <summary>Updates texts and charts.</summary>
    public void Update(InputState s)
    {
        var imu = _ctx.Device.Imu;
        Vm.Update(s, imu);

        if (_tab != Sensors) return;

        var (gyro, accel) = TesterViewModel.Sensors(s, imu);
        Gyro.Push(gyro.X, gyro.Y, gyro.Z);
        Accel.Push(accel.X, accel.Y, accel.Z);
    }
}
