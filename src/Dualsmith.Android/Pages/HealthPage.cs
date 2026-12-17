// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Views;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Remote;
using Dualsmith.ViewModels;
using Google.Android.Material.Button;

namespace Dualsmith.Droid;

/// <summary>Battery history, stick wear, the controller's own counters and the power button.</summary>
internal sealed class HealthPage(RemoteClient client) : Page(client)
{
    private readonly InfoList _battery = new(), _facts = new();

    private readonly (TextView Text, DriftChart Chart) _left = (Ui.Note(), new()), _right = (Ui.Note(), new());
    private ConditionViewModel? _vm;

    private readonly LinearLayout _counters = Ui.Stack();
    private readonly TextView _countersNote = Ui.Note("info.LifetimeCountersKeptByTheController");
    private MaterialButton _read = null!;
    private RemoteUsage? _usage;

    protected override RemoteTopic Topic => RemoteTopic.Health;

    public override View Build()
    {
        _battery.Set("android.Battery", "-");
        _battery.Set("health.TimeLeft", "-");
        _read = Ui.Button("info.Read", Read);
        StateChanged();

        var power = new List<View>
        {
            Ui.Button("info.RestartTheController", Restart, icon: Resource.Drawable.ic_restart)
        };

        if (Client.Pad?.IsBluetooth == true)
        {
            power.Add(Ui.Button(
                "tray.TurnOffTheController", () => Switch(RemotePower.Off), icon: Resource.Drawable.ic_off));
        }

        return Ui.Groups(
            Ui.Stack(8, Ui.Group("health.Battery", _battery), Ui.GroupNote("health.BatteryNote")),
            Ui.Stack(
                8,
                Ui.Group(
                    "health.StickHistory",
                    new Segment(Ui.Stack(8, Ui.Text("common.LeftStick"), _left.Text, _left.Chart)),
                    new Segment(Ui.Stack(8, Ui.Text("common.RightStick"), _right.Text, _right.Chart))),
                Ui.GroupNote("health.StickHistoryNote")),
            Ui.Group("info.ButtonPresses", new Segment(Ui.Stack(_countersNote, _counters, _read))),
            Ui.Group("info.Facts", _facts),
            Ui.Stack([.. power]));
    }

    private void Read()
    {
        _read.Enabled = false;
        _countersNote.Show(Loc.T("info.Reading"));
        Client.Send(new FromPhone { ReadUsage = true });
    }

    private void Restart() =>
        Ui.Confirm(
            "info.RestartTheControllerNow",
            "info.WhatTheRestartDoes",
            "info.Restart",
            () => Switch(RemotePower.Restart));

    private void Switch(RemotePower power) => Client.Send(new FromPhone { Power = power });

    public override void StateChanged()
    {
        if (Client.Pad is not { } pad) return;

        var link = Battery.Text(Client.State.Link);
        _facts.Set("common.Connection", link != "" ? link : pad.IsBluetooth ? "Bluetooth" : "USB");
        ShowCounters(pad);
        if (Client.Health is not { } health) return;

        if (health.Firmware != "")
        {
            _facts.Set("info.UpdateVersion", health.Firmware);
        }

        // Each message creates a new history object.
        _vm = new ConditionViewModel(health.History, Profile, () => health.Use);
        Show(Client.Live?.Input);
        if (_vm.Sticks is not [var left, var right]) return;

        Show(left, _left.Text, _left.Chart);
        Show(right, _right.Text, _right.Chart);
    }

    private void ShowCounters(RemotePad pad)
    {
        if (Client.Usage is not { } usage || usage == _usage) return;

        _usage = usage;
        _read.Enabled = true;
        _counters.RemoveAllViews();
        if (UsageStats.Parse(usage.Block, pad.IsEdge, usage.Firmware) is not { } stats)
        {
            _countersNote.Show(Loc.T(
                pad.IsBluetooth ? "info.TheControllerDidNotAnswerThese" : "info.TheControllerDidNotAnswer"));
            return;
        }

        _countersNote.Show(Loc.T(
            stats.IsFull ? "info.LifetimeCountersKeptByTheController" : "info.ThisFirmwareGivesOnlyTheTotal"));
        var report = UsageReport.From(stats);

        if (report.Buttons.Length > 0)
        {
            Add(Ui.Text(report.Total));
            foreach (var pair in report.Buttons.Chunk(2))
            {
                Add(Ui.Columns(16, [.. pair.Select(Presses)]));
            }
        }

        foreach (var group in report.Groups)
        {
            Add(Ui.Caption(group.Title));
            Add(Ui.Stack(6, [.. group.Rows.Select(r => Ui.Titled(Ui.Note(r.Name), Ui.Note(r.Value)))]));
        }

        void Add(View row) => _counters.AddView(
            row,
            new LinearLayout.LayoutParams(LinearLayout.LayoutParams.MatchParent, LinearLayout.LayoutParams.WrapContent)
            {
                TopMargin = _counters.ChildCount > 0 ? Ui.Dp(12) : 0
            });
    }

    // Shows how often a button was pressed. The bar is relative to the most used button.
    private static View Presses(PressCount button) =>
        Ui.Stack(4, Ui.Titled(Ui.Note(button.Name), Ui.Text(button.Value)), new LevelBar { Value = button.Part });

    private static void Show(StickCurve curve, TextView text, DriftChart chart)
    {
        text.Show(curve.Text);
        chart.Show(curve);
    }

    private void Show(InputState? s)
    {
        if (s == null || _vm is not { } vm) return;

        vm.Update(s);
        _battery.Set("health.TimeLeft", vm.LeftNote == "" ? vm.Left : $"{vm.Left}\n{Loc.T(vm.LeftNote)}");

        foreach (var ((_, name), time) in ConditionViewModel.Uses.Zip(vm.Full))
        {
            // No estimate until 10% of the battery have been used.
            if (time != "-")
            {
                _battery.Set($"{Loc.TitleWithColon("health.FullBattery")}{Loc.T(name)}", time);
            }
        }
    }

    public override void Frame(InputState s)
    {
        if (!s.IsFullReport) return;

        _battery.Set("android.Battery", Battery.Text(s));
        Show(s);
    }
}
