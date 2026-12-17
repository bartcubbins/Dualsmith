// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Graphics.Drawables;
using Android.Views;
using Dualsmith.Core;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.History;
using Dualsmith.Core.Remote;
using Dualsmith.ViewModels;
using Buttons = Dualsmith.Core.DualSense.Buttons;
using Color = Android.Graphics.Color;

namespace Dualsmith.Droid;

/// <summary>Tests all inputs. Pressed buttons stay highlighted and the sticks draw their outer edge.</summary>
internal sealed class TesterPage(RemoteClient client) : Page(client)
{
    private const byte Shake = 200;
    // In frames, faster changes are unreadable.
    private const int TextEvery = 6;

    private readonly Lock _feeding = new();

    // Asking the theme takes too long to do it for every button in every frame.
    private readonly (Color Back, Color Front)
        _pressedColors = (Ui.Accent, Ui.OnAccent),
        _seenColors = (Ui.Good, Color.White),
        _usualColors = (Ui.Inset, Ui.OnSurface);

    private readonly List<ButtonChip> _buttons = [];
    private readonly TextView _pressed = Ui.Note();
    private readonly StickPlot _left = new(), _right = new();
    private readonly LevelBar _l2 = new(), _r2 = new();
    private readonly TextView _l2Text = Ui.Note(), _r2Text = Ui.Note();
    private readonly TouchpadPlot _touchpad = new();
    private readonly InfoList _motion = new();
    private readonly LinkChartViewModel _link = new(Store.Settings.LinkChart, Store.Save);
    private readonly LinkChart _linkChart = new();
    private readonly TextView _linkQuality = Ui.Note();
    private Pair _sticks = null!;
    private PadCheck _check = new(client.Pad?.IsEdge == true);
    private Setting<bool> _resistance = null!;
    private int _frame;

    private sealed class ButtonChip(Buttons button, TextView text, GradientDrawable shape)
    {
        private (Color Back, Color Front)? _shown;

        public Buttons Button => button;
        public TextView Text => text;

        public void Show((Color Back, Color Front) colors)
        {
            if (_shown == colors) return;

            _shown = colors;
            shape.SetColor(colors.Back);
            text.SetTextColor(colors.Front);
        }
    }

    protected override RemoteTopic Topic => RemoteTopic.Sticks;

    public override View Build()
    {
        var heavy = false;
        _resistance = new Setting<bool>(() => heavy, v => heavy = v, () => Test(0, 0));
        _sticks = new Pair("common.LeftStick", _left, "common.RightStick", _right);

        foreach (var (button, name) in _check.All)
        {
            var text = Ui.Chip(name, out var shape);
            _buttons.Add(new ButtonChip(button, text, shape));
        }

        Client.Tracked += Feed;
        return Ui.Groups(
            Ui.Group(
                "tester.PressEveryButton",
                new Segment(Ui.Stack(Ui.Flow([.. _buttons.Select(b => b.Text)]), _pressed))),
            Ui.Group(
                "common.Sticks", new Segment(Ui.Stack(_sticks.View, Ui.Note("tester.RotateTheSticksAlongTheEdge")))),
            Ui.Group("common.Triggers",
                new Segment(Ui.Stack(8, Ui.Titled(Ui.Text("L2"), _l2Text), _l2)),
                new Segment(Ui.Stack(8, Ui.Titled(Ui.Text("R2"), _r2Text), _r2)),
                Ui.Toggle("tester.TurnTheResistanceOn", _resistance, "tester.ResistanceIsFeltHalfway")),
            Ui.Group("common.Vibration",
                new Segment(Ui.Stack(
                    Ui.Columns(
                        Ui.Button("tester.LeftMotorStrong", () => Test(Shake, 0)),
                        Ui.Button("tester.RightMotorWeak", () => Test(0, Shake))),
                    Ui.Note("tester.TheLeftIsStronger")))),
            Ui.Stack(8, Ui.WithInlineIcons(Ui.Caption("common.Touchpad")), _touchpad),
            Ui.Group("tester.Sensors", _motion),
            Ui.Stack(
                8,
                Ui.Group(
                    "common.Connection",
                    new Segment(Ui.Stack(8, Ui.Text("tester.LongestPause"), _linkQuality, _linkChart)),
                    Ui.Combo("tester.ChartSpeed", LinkChartViewModel.PointChoices, _link.PointMs),
                    Ui.Combo("tester.ChartLength", LinkChartViewModel.LengthChoices, _link.Seconds)),
                Ui.GroupNote("tester.AboutThePauses")),
            Ui.Button("health.Again", Restart, icon: Resource.Drawable.ic_restart));
    }

    // The PC stops the vibration automatically.
    private void Test(byte left, byte right) =>
        Client.Send(new FromPhone { Test = new RemoteTest(left, right, _resistance.Value) });

    private void Restart()
    {
        using var hold = _feeding.EnterScope();
        _check = new PadCheck(Client.Pad?.IsEdge == true);
    }

    // Called for every report on a background thread. Sampling once per frame would miss parts of the edge.
    private void Feed(InputState s)
    {
        using var hold = _feeding.EnterScope();
        _check.Feed(s);
    }

    public override void Frame(InputState s)
    {
        using var hold = _feeding.EnterScope();
        _check.Feed(s);

        foreach (var chip in _buttons)
        {
            chip.Show(s.IsPressed(chip.Button) ? _pressedColors
                : (_check.Seen & chip.Button) != 0 ? _seenColors
                : _usualColors);
        }

        _left.Update(StickProcessor.Normalize(s.LeftX, s.LeftY), gate: _check.LeftGate);
        _right.Update(StickProcessor.Normalize(s.RightX, s.RightY), gate: _check.RightGate);
        _l2.Value = s.L2 / 255.0;
        _r2.Value = s.R2 / 255.0;
        _touchpad.Update(s);

        if (_frame++ % TextEvery == 0)
        {
            ShowTexts(s);
            _link.Update(Client.Link, Client.State.Link);
            _linkChart.Show(_link.Curve);
            _linkQuality.Show(_link.QualityText);
            _linkQuality.Visible(_link.QualityText != "");
        }
    }

    private void ShowTexts(InputState s)
    {
        var (seen, all, _) = _check.Pressed;
        _pressed.Show(Loc.F("tester.CheckedOf", seen, all));
        _l2Text.Show(Ui.Percent(s.L2 / 255.0));
        _r2Text.Show(Ui.Percent(s.R2 / 255.0));

        var (left, right) = _check.Circles;
        ShowStick(_sticks.LeftState, s.LeftX, s.LeftY, left);
        ShowStick(_sticks.RightState, s.RightX, s.RightY, right);
        if (!s.IsFullReport) return;

        _motion.Set("tester.GyroscopeS", Axes(ImuCalibration.DefaultGyro(s.GyroX, s.GyroY, s.GyroZ), "0"));
        _motion.Set("tester.AccelerometerG", Axes(ImuCalibration.DefaultAccel(s.AccelX, s.AccelY, s.AccelZ), "0.0"));
    }

    private static void ShowStick(TextView text, byte x, byte y, double? circle)
    {
        var at = StickProcessor.Normalize(x, y);
        var error = circle is { } c ? Loc.F("tester.CircleError", c) : Loc.T("tester.RotateAlongTheEdge");
        text.Show($"{at.x:0.00}   {at.y:0.00}\n{error}");
    }

    private static string Axes((double X, double Y, double Z) v, string format) =>
        $"X {v.X.ToString(format)}   Y {v.Y.ToString(format)}   Z {v.Z.ToString(format)}";

    public override void Close()
    {
        Client.Tracked -= Feed;
        Client.Send(new FromPhone { Quiet = true });
        base.Close();
    }
}
