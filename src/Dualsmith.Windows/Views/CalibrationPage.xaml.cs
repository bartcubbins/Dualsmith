// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>Software calibration of sticks and triggers, calibration stored in the controller, and gyroscope.</summary>
public sealed partial class CalibrationPage : DevicePage
{
    // Tab indexes.
    private const int InTheController = 1, Gyroscope = 2;

    private readonly CircularityMeter _leftGate = new(), _rightGate = new();
    private readonly TriggerCard _l2, _r2;
    private SoftwareCalibrationStatus? _status;
    // Only with shared settings.
    private BothSticks? _both;
    // Only with separate settings.
    private StickCard? _left, _right;
    private Columns? _each;

    private HardwareCalibrationViewModel Hardware { get; }
    private SoftwareCalibrationViewModel Software { get; }
    private GyroCalibrationViewModel Gyro { get; }

    public override bool NeedsSticks => Places.Chosen != Gyroscope;

    internal CalibrationPage(PageFrame frame, DeviceContext ctx) : base(frame, ctx)
    {
        var device = ctx.Device;
        Hardware = new HardwareCalibrationViewModel(
            new HardwareCalibration(device), ctx.Backups, device.Key, ResetGates)
        {
            Confirm = (title, text, ok) => this.Confirm(title, text, ok),
            PickSavePath = DataFile.PickSavePath,
            PickFileToOpen = DataFile.PickFileToOpen,
        };
        Software = new SoftwareCalibrationViewModel(
            ctx.Shown, () => device.State, ResetGates, ctx.SaveShown, ctx.Backups, device.Key)
        {
            PickSavePath = DataFile.PickSavePath,
            PickFileToOpen = DataFile.PickFileToOpen,
        };
        Gyro = ctx.CreateGyro();
        InitializeComponent();

        SoftwareBackups.Show(Software);
        TriggerCards.Children.Add(_l2 = new TriggerCard(Software.L2));
        TriggerCards.Children.Add(_r2 = new TriggerCard(Software.R2));
        Ui.Bind(Software.SameSticks, nameof(Software.SameSticks.Value), ArrangeSticks);
        ShowStatus();

        HardwareBackups.Show(Hardware);
        Ui.Bind(Hardware, nameof(Hardware.Status), ShowHardwareStatus);
        Ui.Bind(Hardware, nameof(Hardware.LeftValues), () => Fill(LeftStored, Hardware.LeftValues));
        Ui.Bind(Hardware, nameof(Hardware.RightValues), () => Fill(RightStored, Hardware.RightValues));
        _ = Hardware.Check(hw => hw.GetBlockReason(device.IsBluetooth, device.Firmware));

        // The static picture of simple mode cannot rotate.
        if (AppServices.Settings.Settings.SimpleMode)
        {
            GyroPictures.Children.Remove(Position);
        }

        Ui.Bind(Gyro, nameof(Gyro.Correction), () => Correction.Set("gyro.Correction", Gyro.Correction));
        Places.Chosen = frame.Kept is int tab ? tab : 0;
        if (Places.Chosen == Gyroscope)
        {
            ResetGyroView();
        }
    }

    public override void RefreshSettings()
    {
        Software.Refresh();
        Gyro.Refresh();
    }

    private void SelectTab(int tab)
    {
        Frame.Kept = tab;
        if (tab == Gyroscope)
        {
            ResetGyroView();
        }
    }

    /// <summary>Whether games receive the software calibration, now or with the profile being edited.</summary>
    internal static SoftwareCalibrationStatus GetStatus(DeviceContext ctx) => ctx.Draft is { } draft
        ? SoftwareCalibrationStatus.From(draft.Profile.Emulation, draft.Profile.Runs, true)
        : SoftwareCalibrationStatus.From(ctx.Profile.Emulation, ctx.Seen);

    private void ShowStatus()
    {
        var status = GetStatus(Context);
        if (status == _status) return;

        _status = status;
        Works.Title = Loc.T(status.Title);
        Works.Message = Loc.T(status.Text);
        Works.Severity = status.Works ? InfoBarSeverity.Success : InfoBarSeverity.Warning;
        Works.ActionButton.Visibility = VisibleIf.Not(status.Works);
    }

    private void ArrangeSticks()
    {
        FrameworkElement next = Software.SameSticks.Value
            ? _both ??= new BothSticks(Software) : _each ??= CreateColumns();
        if (Sticks.Children.Contains(next)) return;

        Sticks.Children.Clear();
        Sticks.Children.Add(next);
    }

    private Columns CreateColumns()
    {
        _left = new StickCard(Software, Software.Left, "common.LeftStick");
        _right = new StickCard(Software, Software.Right, "common.RightStick");
        return new Columns { MinColumnWidth = 440, Children = { _left, _right } };
    }

    /// <summary>Errors of a stick before and after calibration with the selected algorithm.</summary>
    internal static string Quality(StickViewModel stick)
    {
        var (before, after) = StickQuality.Compare(stick.Model);
        if (!stick.Model.Calibration.HasEdge)
        {
            return Loc.F("calibration.CenterBeforeAndAfter", before.Center, after.Center);
        }

        return Loc.F("calibration.BeforeAndAfter", before.Center, after.Center, before.Circle, after.Circle);
    }

    private void CalibrateSticks(object sender, RoutedEventArgs e) =>
        new CalibrationDialog(Context, Software).Open(this);

    private void MeasureDeadZone(object sender, RoutedEventArgs e) => new DeadzoneDialog(Context, Software).Open(this);

    private void CenterByHand(object sender, RoutedEventArgs e) => new CenterDialog(Context, Software).Open(this);

    private void CalibrateTriggers(object sender, RoutedEventArgs e) =>
        new TriggerDialog(Context, Software).Open(this);

    private void ChooseWhatGamesSee(object sender, RoutedEventArgs e) => Frame.Go("emulation", Context.Draft?.Id);

    private void ShowHardwareStatus()
    {
        var s = Hardware.Status;
        var isBad = s.Kind is StatusKind.Warning or StatusKind.Error;
        Problem.Severity = s.Kind == StatusKind.Error ? InfoBarSeverity.Error : InfoBarSeverity.Warning;
        Problem.Title = s.Title;
        Problem.Message = s.Message;
        Problem.IsOpen = isBad;
        Problem.Visibility = isBad ? Visibility.Visible : Visibility.Collapsed;
        HardwareLead.State = isBad ? ""
            : s.Message == "" ? s.Title
            : $"{s.Title}. {s.Message}";
    }

    private static void Fill(InfoTable table, (string Name, string Value)[] values)
    {
        foreach (var (name, value) in values)
        {
            table.Set(name, value);
        }
    }

    private void Calibrate(bool center, bool range) => new HardwareDialog(Context, Hardware, center, range).Open(this);

    private void CalibrateHardware(object sender, RoutedEventArgs e) => Calibrate(true, true);

    private void CalibrateCenter(object sender, RoutedEventArgs e) => Calibrate(true, false);

    private void CalibrateEdges(object sender, RoutedEventArgs e) => Calibrate(false, true);

    private void RestartPad(object sender, RoutedEventArgs e) => Restart.Confirm(this, Context);

    private void ResetCircle(object sender, RoutedEventArgs e) => ResetGates();

    private void ResetGates()
    {
        _leftGate.Reset();
        _rightGate.Reset();
    }

    private static string GetPlace((double x, double y) p, CircularityMeter gate) =>
        $"X {p.x,6:0.000}  Y {p.y,6:0.000}\n"
        + $"{Loc.T("calibration.CircleError")} {(gate.Visited < 60 ? "-" : $"{gate.AverageErrorPercent:0.0}%")}";

    private void CalibrateGyro(object sender, RoutedEventArgs e) => new GyroDialog(Context, Gyro).Open(this);

    private void OnResetView(object sender, RoutedEventArgs e) => ResetGyroView();

    private void ResetGyroView()
    {
        Gyro.Recenter();
        GyroPad.ResetView();
    }

    protected internal override void OnLeave()
    {
        _ = Hardware.Close();
        Software.Cancel();
    }

    protected internal override void OnReport(DualSenseDevice device, InputState s)
    {
        var l = StickProcessor.Normalize(s.LeftX, s.LeftY);
        var r = StickProcessor.Normalize(s.RightX, s.RightY);
        _leftGate.Feed(l.x, l.y);
        _rightGate.Feed(r.x, r.y);
        Software.Feed(s);
        Hardware.Feed(s);
        Gyro.Feed(s, device.Imu);
    }

    protected internal override void OnSmoothFrame(InputState s)
    {
        switch (Places.Chosen)
        {
            case Gyroscope:
                if (StepDialog.IsOpen) return;

                GyroPad.Update(Context, s, Gyro.Motion.Relative);
                var (raw, corrected) = Gyro.Aim;
                Aim.Update(raw, corrected);
                break;
            case InTheController:
                LeftPlot.Update(StickProcessor.Normalize(s.LeftX, s.LeftY), gate: _leftGate);
                RightPlot.Update(StickProcessor.Normalize(s.RightX, s.RightY), gate: _rightGate);
                break;
            default:
                if (Software.SameSticks.Value)
                {
                    _both?.Update(s);
                }
                else
                {
                    _left?.Update(s.LeftX, s.LeftY);
                    _right?.Update(s.RightX, s.RightY);
                }

                _l2.Update();
                _r2.Update();
                break;
        }
    }

    protected internal override void OnFrame(InputState s)
    {
        LeftPlace.Text = GetPlace(StickProcessor.Normalize(s.LeftX, s.LeftY), _leftGate);
        RightPlace.Text = GetPlace(StickProcessor.Normalize(s.RightX, s.RightY), _rightGate);
        Software.Update();
        ShowStatus();
        if (Places.Chosen != Gyroscope) return;

        Gyro.Update();
        var turning = Gyro.Turning;
        Turning.Push(turning.X, turning.Y, turning.Z);
    }
}
