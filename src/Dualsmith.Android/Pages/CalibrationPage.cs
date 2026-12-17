// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Views;
using Dualsmith.Core;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.History;
using Dualsmith.Core.Remote;
using Dualsmith.ViewModels;

namespace Dualsmith.Droid;

/// <summary>
/// Software calibration of sticks, triggers and gyroscope, stored on the PC. The calibration stored in the controller
/// requires a cable and is only available on the PC.
/// </summary>
internal sealed class CalibrationPage(RemoteClient client, Action<MainActivity.Tab> open) : Page(client)
{
    private const int Sticks = 0, Triggers = 1, Gyroscope = 2;

    // Selected section, preserved while the app runs.
    private static int _kept;

    private readonly View?[] _places = new View?[3];
    private readonly FrameLayout _place = new(Ui.Context);
    private readonly List<Action<InputState>> _live = [];
    private readonly List<(TextView Title, TextView Text)> _works = [];
    private readonly InfoList _gyro = new();
    private readonly TextView _verdict = Ui.Text(), _gyroLast = Ui.Note();
    private SoftwareCalibrationViewModel _vm = null!;
    private Setting<bool> _automatic = null!;
    private bool _isAutomatic = true;
    private StepSheet? _sheet;

    protected override RemoteTopic Topic => _kept == Gyroscope ? RemoteTopic.Gyro : RemoteTopic.Sticks;

    private SoftwareCalibrationStatus Status =>
        SoftwareCalibrationStatus.From(Profile.Emulation, Client.State.Emulation);

    public override View Build()
    {
        _vm = new SoftwareCalibrationViewModel(
            Profile, () => Client.Live?.Input ?? new InputState(), () => { }, Edited("Calibration"));
        _automatic = new Setting<bool>(() => _isAutomatic, v =>
        {
            _isAutomatic = v;
            Client.Send(new FromPhone { Gyro = v ? GyroAction.Automatic : GyroAction.ByHand });
        });
        Client.Tracked += _vm.Feed;

        var all = Ui.Groups(
            Ui.Tabs(["common.Sticks", "common.Triggers", "emulation.Gyroscope"], _kept, Choose), _place);
        Show();
        return all;
    }

    private void Choose(int part)
    {
        _kept = part;
        Client.Follow(Topic);
        Show();
    }

    private void Show()
    {
        _place.RemoveAllViews();
        _place.AddView(_places[_kept] ??= _kept switch
        {
            Gyroscope => GyroPlace(),
            Triggers => TriggersPlace(),
            _ => SticksPlace(),
        });
        StateChanged();
    }

    private void Open(StepSheet sheet)
    {
        if (_sheet?.IsOpen == true) return;

        _sheet = sheet;
        sheet.Open();
    }

    // Shows whether games currently receive calibrated input, and where to change that.
    private Segment StatusSegment()
    {
        var (title, text) = (Ui.Text(), Ui.Note());
        _works.Add((title, text));
        return new Segment(
            Ui.Line(null, Ui.Stack(2, title, text), Ui.Icon(Resource.Drawable.ic_next, Ui.Muted)),
            () => open(MainActivity.Tab.Games));
    }

    private View SticksPlace()
    {
        var last = Ui.Note();
        Ui.Bind(_vm, () => last.Show(_vm.Progress));
        var (left, right) = (new StickPlot(), new StickPlot());
        var pair = new Pair("common.LeftStick", left, "common.RightStick", right);

        Ui.Bind(_vm, () =>
        {
            pair.LeftState.Show(StickSheet.Quality(_vm.Left));
            pair.RightState.Show(StickSheet.Quality(_vm.Right));
            pair.LeftState.Visible(_vm.IsCalibrated);
            pair.RightState.Visible(_vm.IsCalibrated);
        });
        _live.Add(s =>
        {
            Update(left, _vm.Left, s.LeftX, s.LeftY);
            Update(right, _vm.Right, s.RightX, s.RightY);
        });

        // Shared or separate settings for both sticks.
        var settings = new FrameLayout(Ui.Context);
        View? both = null, each = null;
        Ui.Bind(_vm.SameSticks, () =>
        {
            var next = _vm.SameSticks.Value
                ? both ??= StickSettings(
                    "common.Sticks",
                    _vm.Left,
                    s => Math.Max(_vm.Left.Tilt(s.LeftX, s.LeftY), _vm.Right.Tilt(s.RightX, s.RightY)))
                : each ??= Ui.Groups(
                    StickSettings("common.LeftStick", _vm.Left, s => _vm.Left.Tilt(s.LeftX, s.LeftY)),
                    StickSettings("common.RightStick", _vm.Right, s => _vm.Right.Tilt(s.RightX, s.RightY)));
            if (next.Parent != null) return;

            settings.RemoveAllViews();
            settings.AddView(next);
        });

        return Ui.Groups(
            new Segments(StatusSegment()),
            Ui.Stack(
                new Segments(new Segment(Ui.Stack(pair.View, last))),
                Ui.Button("calibration.CalibrateTheSticks", () => Open(new StickSheet(_vm, IsUsed)), true),
                Ui.Columns(
                    Ui.Button("calibration.FindTheDeadZone", () => Open(new DeadzoneSheet(_vm, IsUsed))),
                    Ui.Button("calibration.CenterByHand", () => Open(new CenterSheet(_vm))))),
            new Segments(Ui.Toggle("calibration.SameForBothSticks", _vm.SameSticks)),
            settings,
            ResetButton());
    }

    private bool IsUsed() => Status.Works;

    private static void Update(StickPlot plot, StickViewModel stick, byte x, byte y) =>
        plot.Update(
            StickProcessor.Process(x, y, stick.Model), StickProcessor.Normalize(x, y), stick.Model.InnerDeadzone);

    private ResponseGraph Graph(Func<double, double> response, Func<InputState, double> tilt)
    {
        var graph = new ResponseGraph(response);
        Ui.Bind(_vm, graph.Invalidate);
        _live.Add(s => graph.Update(tilt(s)));

        return graph;
    }

    private View StickSettings(string title, StickViewModel stick, Func<InputState, double> tilt) =>
        Ui.Group(title,
            new Segment(Ui.Stack(8, Graph(stick.Response, tilt), Ui.Note("calibration.AboutTheGraph"))),
            Ui.Combo("calibration.CalibrationAlgorithm", StickViewModel.Algorithms, stick.Algorithm),
            Ui.Combo("calibration.DeadZoneShape", StickViewModel.Deadzones, stick.Deadzone),
            Ui.Slider("calibration.DeadZoneSize", 0, 0.5, 0.01, stick.InnerDeadzone, Ui.Percent),
            Ui.Slider("calibration.OuterLimit", 0.6, 1, 0.01, stick.OuterDeadzone, Ui.Percent),
            Ui.Slider("calibration.AntiDeadZone", 0, 0.4, 0.01, stick.AntiDeadzone, Ui.Percent),
            Ui.Combo("calibration.ResponseCurve", StickViewModel.Curves, stick.Curve),
            Ui.Slider("calibration.CurveStrength", 1, 4, 0.1, stick.CurveStrength),
            Ui.Slider("common.Sensitivity", 0.5, 2, 0.05, stick.Sensitivity, Ui.Percent),
            Ui.Toggle("calibration.CircleSquare", stick.CircleToSquare),
            Ui.Toggle("common.InvertX", stick.InvertX),
            Ui.Toggle("common.InvertY", stick.InvertY));

    private View TriggersPlace() => Ui.Groups(
        new Segments(StatusSegment()),
        Ui.Button("calibration.CalibrateTheTriggers", () => Open(new TriggerSheet(_vm, IsUsed)), true),
        TriggerSettings(_vm.L2),
        TriggerSettings(_vm.R2),
        ResetButton());

    private View TriggerSettings(TriggerViewModel trigger)
    {
        var travel = Ui.Note();
        Ui.Bind(trigger, () => travel.Show(trigger.Travel));
        return Ui.Group(trigger.Name,
            new Segment(Ui.Stack(8, Graph(trigger.Response, _ => trigger.Pressed), travel)),
            Ui.Slider("calibration.DeadZone", 0, 0.5, 0.01, trigger.Deadzone, Ui.Percent),
            Ui.Slider("calibration.FullPressAt", 0.2, 1, 0.01, trigger.OuterDeadzone, Ui.Percent),
            Ui.Combo("calibration.ResponseCurve", StickViewModel.Curves, trigger.Curve),
            Ui.Slider("calibration.CurveStrength", 1, 4, 0.1, trigger.CurveStrength));
    }

    // The PC keeps a backup of the measured values.
    private View ResetButton() => Ui.Button("calibration.Reset", () => Ui.Confirm(
        "android.ResetTheCalibration",
        "android.WhatTheResetDoes",
        "calibration.Reset",
        () => _vm.ResetCommand.Execute(null)));

    private View GyroPlace() => Ui.Groups(
        Ui.Stack(
            Ui.Group("gyro.Calibration", new Segment(Ui.Stack(4, _verdict, _gyroLast))),
            Ui.Button("gyro.CalibrateIt", () => Open(new GyroSheet(Client)), true)),
        Ui.Group("gyro.DriftInAMinute", _gyro),
        new Segments(Ui.Toggle("gyro.Automatic", _automatic, "gyro.AutomaticNote")),
        Ui.GroupNote("gyro.WhatItIsFor"),
        Ui.Button("calibration.Reset", () => Client.Send(new FromPhone { Gyro = GyroAction.Reset })));

    public override void Refresh()
    {
        _vm.Refresh();
        StateChanged();
    }

    public override void StateChanged()
    {
        var status = Status;
        foreach (var (title, text) in _works)
        {
            title.Show(Loc.T(status.Title));
            title.SetTextColor(Ui.ForText(status.Works ? Ui.Good : Ui.Fair));
            // The usual text refers to the hardware calibration, which is only available on the PC.
            text.Show(Loc.T(status.Text == "calibration.GamesSeeTheControllerItself"
                ? "android.CalibrationNeedsTheEmulation"
                : status.Text));
        }

        if (_kept != Gyroscope || Client.Gyro is not { } gyro) return;

        _verdict.Show(Loc.T(GyroCalibrationViewModel.GetVerdict(PadCheck.Drift(gyro.After))));
        _gyroLast.Show(gyro.At is { } at ? Loc.F("calibration.Calibrated", at) : Loc.T("gyro.NotCalibratedYet"));
        _gyro.Set("gyro.WithoutCorrection", GyroSheet.Drift(gyro.Before));
        _gyro.Set("gyro.WithCorrection", GyroSheet.Drift(gyro.After));

        if (_isAutomatic != gyro.Automatic)
        {
            _isAutomatic = gyro.Automatic;
            _automatic.Refresh();
        }
    }

    public override void Frame(InputState s)
    {
        if (_sheet?.IsOpen == true)
        {
            _sheet.Frame(s);
            return;
        }

        if (_kept == Gyroscope) return;

        _vm.Update();
        foreach (var update in _live)
        {
            update(s);
        }
    }

    public override void Close()
    {
        _sheet?.Close();
        Client.Tracked -= _vm.Feed;
        _vm.Cancel();
        base.Close();
    }
}
