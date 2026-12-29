// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Views;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Remote;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Google.Android.Material.CheckBox;
using Google.Android.Material.RadioButton;

namespace Dualsmith.Droid;

/// <summary>Emulation settings. The rows below open separate screens.</summary>
/// <param name="part">Section to show, null for the overview.</param>
internal sealed class GamesPage(RemoteClient client, string? part, Action<string> open) : Page(client)
{
    private const string
        Triggers = "common.AdaptiveTriggers",
        AllButtons = "emulation.Buttons",
        Sticks = "emulation.SticksAndTriggers",
        Rumble = "emulation.EffectsFromTheGame",
        Gyro = "emulation.Gyroscope",
        Pad = "common.Touchpad";

    // If the virtual controller has not appeared by then, it never will.
    private static readonly TimeSpan SwitchTime = TimeSpan.FromSeconds(5);

    private EmulationViewModel _vm = null!;
    private TaskCompletionSource? _switched;
    private EmulationTarget _wanted;
    private readonly LevelBar _l2 = new(), _r2 = new();

    public override View Build()
    {
        var e = Profile.Emulation;
        // The PC applies hiding and triggers when it receives the settings.
        var vm = _vm = new EmulationViewModel(
            e, Client.Pad?.IsEdge == true, Switch, () => { }, () => { }, Edited(nameof(Profile.Emulation)));
        StateChanged();

        return part switch
        {
            Triggers => TriggersPart(vm),
            AllButtons => ButtonsPart(vm),
            Sticks => SticksPart(vm),
            Rumble => RumblePart(vm),
            Gyro => GyroPart(vm),
            Pad => TouchpadPart(vm),
            _ => Start(vm),
        };
    }

    private View Start(EmulationViewModel vm)
    {
        var problem = Ui.Note();
        problem.SetTextColor(Ui.Color(Resource.Attribute.colorError));
        Ui.Bind(vm, () => problem.Show(Loc.T(vm.Problem)));

        Segment Part(string name, int icon, Func<string> state) => Ui.Link(icon, name, vm, state, () => open(name));

        return Ui.Groups(
            Ui.Group("emulation.WhatGamesSee", [
                .. EmulationViewModel.Choices
                    .Where(c => c.Target != EmulationTarget.XboxSeries || Client.State.HasXboxSeries)
                    .Select(Choice),
                Ui.ShowWhen(vm, () => vm.Problem != "", new Segment(problem)),
                Ui.NoteSegment("emulation.OnlineGames"),
                Client.State.CanHide
                    ? Ui.Toggle("emulation.HideTheRealDualSenseFromGames", vm.HideRealController)
                    : Ui.NoteSegment("android.DriversAreInstalledOnThePc")]),
            new Segments(
                Part(Triggers, Resource.Drawable.ic_trigger, () => vm.TriggersState),
                Part(AllButtons, Resource.Drawable.ic_buttons, () => vm.ButtonsState),
                Part(Sticks, Resource.Drawable.ic_stick, () => vm.SticksState),
                Part(Rumble, Resource.Drawable.ic_vibration, () => vm.RumbleState),
                Part(Gyro, Resource.Drawable.ic_gyro, () => vm.GyroState),
                Part(Pad, Resource.Drawable.ic_touchpad, () => vm.TouchpadState)));
    }

    private View TriggersPart(EmulationViewModel vm) => Ui.Groups(
        new Segments(
            Ui.ShowWhen(vm, () => vm.GameDrivesTriggers, Ui.NoteSegment("emulation.TheGameControlsTheTriggers")),
            Ui.Combo("triggers.Set", EmulationViewModel.TriggerSets, vm.TriggerSetIndex)),
        Trigger(vm.LeftTrigger, _l2),
        Trigger(vm.RightTrigger, _r2));

    private static View SticksPart(EmulationViewModel vm) => Ui.Groups(
        Ui.Group("common.Sticks",
            Ui.Toggle("emulation.SoftwareCalibrationAndStickCurves", vm.StickProcessing),
            Ui.Toggle("emulation.SwapTheSticks", vm.SwapSticks),
            Ui.Combo("common.LeftStick", EmulationViewModel.StickTargets, vm.LeftStickAs),
            Ui.Combo("common.RightStick", EmulationViewModel.StickTargets, vm.RightStickAs),
            Ui.ShowWhen(
                vm,
                () => vm.StickIsMouse,
                Ui.Slider("emulation.StickPointerSpeed", 0.2, 3, 0.05, vm.PointerSpeed, Ui.Percent))),
        Ui.Group("common.Triggers",
            Ui.Toggle("emulation.TriggerProcessing", vm.TriggerProcessing),
            Ui.Combo("emulation.TriggerMode", EmulationViewModel.TriggerModes, vm.TriggerMode),
            Ui.ShowWhen(
                vm,
                () => vm.UsesThreshold,
                Ui.Slider("emulation.PressThreshold", 0.05, 1, 0.01, vm.TriggerThreshold, Ui.Percent))));

    private static View RumblePart(EmulationViewModel vm) => Ui.Groups(
        CreateGameSection(vm),
        Ui.Group(Ui.Experimental("emulation.HapticsFromTheSound"), [
            Ui.Toggle("games.TurnOn", vm.HapticsFromSound, "emulation.HapticsFromTheSoundNote"),
            .. Ui.ShowAllWhen(
                vm,
                () => vm.HapticsFromSound.Value,
                Ui.NoteSegment("emulation.HapticsOfTheGameItself"),
                Ui.Slider("emulation.HapticsStrength", 0.2, 2, 0.05, vm.HapticsStrength, Ui.Percent),
                Ui.Slider("emulation.HapticsSensitivity", 0, 1, 0.05, vm.HapticsSensitivity, Ui.Percent),
                Ui.NoteSegment("emulation.HapticsSensitivityNote"))]));

    private static Segments CreateGameSection(EmulationViewModel vm) => new([
        Ui.Toggle("common.Vibration", vm.Rumble),
        .. Ui.ShowAllWhen(
            vm,
            () => vm.Rumble.Value,
            Ui.Slider("emulation.VibrationStrength", 0, 2, 0.05, vm.RumbleStrength, Ui.Percent),
            Ui.Toggle("emulation.SwapTheMotors", vm.SwapMotors)),
        Ui.ShowWhen(
            vm,
            () => vm.Rumble.Value && vm.HasTriggerMotors,
            Ui.Toggle("emulation.TriggerMotors", vm.TriggerMotors, "emulation.TriggerMotorsNote")),
        .. Ui.ShowAllWhen(
            vm,
            () => vm.Rumble.Value && !vm.GameDrivesTriggers,
            Ui.Combo("emulation.TriggersAnswer", EmulationViewModel.SidesOfTriggers, vm.AnsweringTriggers),
            Ui.NoteSegment("emulation.TriggersAnswerNote")),
        Ui.ShowWhen(
            vm,
            () => vm.Rumble.Value && vm.TriggersAnswer,
            Ui.Combo("emulation.TriggersAnswerWith", EmulationViewModel.TriggerAnswers, vm.TriggersAnswerWith)),
        Ui.ShowWhen(vm, () => vm.LooksLikeSony, Ui.Toggle("emulation.LightColorFromTheGame", vm.GameLight))]);

    private static Segments GyroPart(EmulationViewModel vm) => new([
        Ui.Combo("emulation.Controls", EmulationViewModel.GyroModes, vm.Gyro),
        .. Ui.ShowAllWhen(
            vm,
            () => vm.UsesGyro,
            Ui.Combo("emulation.ActiveWhen", EmulationViewModel.GyroActivations, vm.GyroWhen),
            Ui.Combo("emulation.GyroTurnsWith", EmulationViewModel.GyroAxes, vm.GyroTurn),
            Ui.Slider("emulation.SensitivityX", 0.1, 5, 0.1, vm.GyroSensitivityX),
            Ui.Slider("emulation.SensitivityY", 0.1, 5, 0.1, vm.GyroSensitivityY),
            Ui.Slider("emulation.GyroSmoothing", 0, 1, 0.05, vm.GyroSmoothing, Ui.Percent),
            Ui.Slider("emulation.GyroAcceleration", 0, 2, 0.05, vm.GyroAcceleration, Ui.Percent),
            Ui.Slider("emulation.DeadZoneS", 0, 10, 0.1, vm.GyroDeadzone)),
        Ui.ShowWhen(
            vm,
            () => vm.UsesGyro && vm.GyroIsStick,
            Ui.Slider("emulation.GyroStickMinimum", 0, 0.5, 0.01, vm.GyroStickMinimum, Ui.Percent)),
        .. Ui.ShowAllWhen(
            vm,
            () => vm.UsesGyro,
            Ui.Toggle("common.InvertX", vm.GyroInvertX),
            Ui.Toggle("common.InvertY", vm.GyroInvertY))]);

    private static Segments TouchpadPart(EmulationViewModel vm) => new(
        Ui.ShowWhen(vm, () => vm.LooksLikeSony, Ui.Toggle("emulation.PassTheTouchpadToTheGame", vm.TouchpadToGame)),
        Ui.Combo("emulation.Controls", EmulationViewModel.TouchpadModes, vm.Touchpad),
        Ui.ShowWhen(
            vm, () => vm.TouchpadIsStick, Ui.Slider("common.Sensitivity", 0.1, 4, 0.1, vm.TouchpadSensitivity)));

    // The PC reports the result with its next state.
    private async Task Switch(EmulationTarget target)
    {
        _wanted = target;
        var switched = _switched = new TaskCompletionSource();
        await Client.SwitchEmulation(target);
        await Task.WhenAny(switched.Task, Task.Delay(SwitchTime));
        _switched = null;
    }

    public override void StateChanged()
    {
        var s = Client.State;
        _vm.Update(s.Emulation, s.EmulationError);

        if (s.Emulation == _wanted || s.EmulationError != "")
        {
            _switched?.TrySetResult();
        }
    }

    public override void Refresh() => _vm.Refresh();

    private Segment Choice(EmulationChoice choice)
    {
        var vm = _vm;
        var radio = new MaterialRadioButton(Ui.Context) { Clickable = false };
        var name = Ui.Text(choice.Name);
        var note = Ui.Note(choice.Text);
        var row = new LinearLayout(Ui.Context) { Orientation = Orientation.Horizontal };

        row.SetGravity(GravityFlags.CenterVertical);
        row.AddView(radio);
        row.AddView(
            Ui.Stack(2, choice.IsExperimental ? Ui.Titled(name, Ui.Badge()) : name, note),
            new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1) { LeftMargin = Ui.Dp(8) });

        var segment = new Segment(row, async () => await vm.Choose(choice.Target))
        {
            ContentDescription = Loc.T(choice.Name)
        };
        Ui.Bind(vm, () =>
        {
            Ui.Mark(segment, radio, name, note, vm.Shown == choice.Target);
            segment.Enabled = !vm.IsSwitching;
        });

        return segment;
    }

    // The trigger position, its effect and the effect settings.
    private static View Trigger(TriggerEffectViewModel vm, LevelBar level)
    {
        var rows = new Segments(
            new Segment(level), Ui.Combo("lighting.Effect", TriggerEffectViewModel.Types, vm.Type));
        var always = rows.ChildCount;
        TriggerEffectType? shown = null;
        Ui.Bind(vm, () =>
        {
            if (shown == vm.Type.Value) return;

            shown = vm.Type.Value;
            rows.RemoveViews(always, rows.ChildCount - always);

            // Raw effects can only be edited on the PC, but their name is shown.
            foreach (var p in vm.Parameters)
            {
                rows.Add(Ui.Slider(p.Name, p.Min, p.Max, 1, p.Value, Ui.FormatInteger));
            }
        });

        return Ui.Group(vm.Name, rows);
    }

    private static View ButtonsPart(EmulationViewModel vm) => Ui.Groups(
        new Segments([.. vm.Buttons.Select(b => ButtonRow(vm, b))]),
        Ui.Group("emulation.Turbo",
            Ui.Toggle("emulation.Turbo", vm.UsesTurbo, "emulation.WhatTurboDoes"),
            Ui.ShowWhen(
                vm.UsesTurbo,
                () => vm.UsesTurbo.Value,
                Ui.Slider("emulation.TurboRateHz", 2, 30, 1, vm.TurboRate, Ui.FormatInteger))),
        new Segments(
            Ui.Toggle(
                "emulation.KeysWithoutEmulation", vm.KeysWithoutEmulation, "emulation.KeysNote")),
        Ui.Button("emulation.RestoreTheStandardButtons", vm.RestoreButtons));

    // The button mapping and its turbo setting.
    private static Segment ButtonRow(EmulationViewModel vm, EmulationViewModel.ButtonRow b)
    {
        // The available targets depend on the emulation type, so query them every time.
        var target = Ui.Note();

        void Show() =>
            target.Show(b.IsKey ? b.KeyName : Loc.T(vm.Targets.First(t => t.Item1 == b.Target.Value).Item2));

        Ui.Bind(vm, Show);
        Ui.Bind(b.Target, Show);
        Ui.Bind(b.Key, Show);
        var turbo = new MaterialCheckBox(Ui.Context) { Text = Loc.T("emulation.Turbo"), Checked = b.Turbo.Value };
        turbo.CheckedChange += (_, e) => b.Turbo.Value = e.IsChecked;
        Ui.Bind(b.Turbo, () => turbo.Checked = b.Turbo.Value);
        Ui.ShowWhen(b.UsesTurbo, () => b.UsesTurbo.Value, turbo);

        var names = Ui.Titled(Ui.Stack(2, Ui.Text(b.Name), target), turbo);
        return new Segment(Ui.Line(null, names, Ui.Icon(Resource.Drawable.ic_open, Ui.Muted)), () =>
        {
            var targets = vm.Targets.ToArray();
            Ui.Choose(
                Loc.F("android.InsteadOf", b.Name),
                [.. targets.Select(t => Loc.T(t.Item2))],
                Array.FindIndex(targets, t => t.Item1 == b.Target.Value),
                i =>
                {
                    b.Target.Value = targets[i].Item1;
                    if (b.IsKey)
                    {
                        KeySheet.Open(b.Name, b.Key);
                    }
                });
        });
    }

    public override void Frame(InputState s) => (_l2.Value, _r2.Value) = (s.L2 / 255.0, s.R2 / 255.0);
}
