// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public class TriggerEffectViewModelTests
{
    [Fact]
    public void ShowsOnlyUsedParameters()
    {
        var e = new TriggerEffect();
        var changes = 0;
        var vm = new TriggerEffectViewModel("L2", e, () => changes++);
        Assert.Empty(vm.Parameters);
        vm.Type.Value = TriggerEffectType.Vibration;
        Assert.Equal(["triggers.Start", "triggers.Amplitude", "common.RateHz"], vm.Parameters.Select(p => p.Name));
        Assert.Equal(255, vm.Parameters[2].Max);
        // Sliders are not exact.
        vm.Parameters[2].Value.Value = 99.9999;
        Assert.Equal((100, 2), (e.Frequency, changes));
        vm.Type.Value = TriggerEffectType.Machine;
        Assert.Equal(40, vm.Parameters.Single(p => p.Name == "common.RateHz").Max);
    }

    [Fact]
    public void AcceptsOnlyCompleteBytes()
    {
        var e = new TriggerEffect { Type = TriggerEffectType.Raw };
        var changes = 0;
        var vm = new TriggerEffectViewModel("L2", e, () => changes++);
        Assert.True(vm.IsRaw);

        foreach (var text in new[] { "", "0", "zz", "2100", vm.Bytes })
        {
            vm.SetBytes(text);
        }

        Assert.Equal(0, changes);
        vm.SetBytes("21 00 01 02 03 04 05 06 07 08 09");
        Assert.Equal((1, (byte)0x21, "2100010203040506070809"), (changes, e.RawBytes[0], vm.Bytes));
    }

    [Fact]
    public void ShapeFollowsTheReport()
    {
        // The controller does not accept a start below 2.
        var weapon = new TriggerEffect { Type = TriggerEffectType.Weapon, Start = 0, End = 5, Strength = 4 };
        Assert.Equal([(0, 0), (0.2, 0), (0.2, 0.5), (0.5, 0.5), (0.5, 0), (1, 0)], GetShape(weapon));

        var raw = new TriggerEffect { Type = TriggerEffectType.Raw };
        Assert.Empty(GetShape(raw));
        weapon.Write(raw.RawBytes);
        Assert.Equal(GetShape(weapon), GetShape(raw));

        static IEnumerable<(double, double)> GetShape(TriggerEffect e) =>
            new TriggerEffectViewModel("L2", e, () => { }).Shape
                .Select(p => (Math.Round(p.Travel, 3), Math.Round(p.Force, 3)))
                .Distinct();
    }

    [Theory]
    [InlineData(TriggerEffectType.Feedback)]
    [InlineData(TriggerEffectType.SlopeFeedback)]
    [InlineData(TriggerEffectType.Bow)]
    [InlineData(TriggerEffectType.Galloping)]
    [InlineData(TriggerEffectType.Vibration)]
    [InlineData(TriggerEffectType.Machine)]
    public void ShapeFitsTheChart(TriggerEffectType type)
    {
        for (var start = 0; start < 10; start++)
        {
            var effect = new TriggerEffect { Type = type, Start = start, End = 9, Frequency = 255 };
            var shape = new TriggerEffectViewModel("L2", effect, () => { }).Shape;
            Assert.Equal((0, 1), (shape[0].Travel, shape[^1].Travel));
            Assert.All(shape, p => Assert.True(p.Travel is >= 0 and <= 1 && p.Force is >= 0 and <= 1));
            Assert.Contains(shape, p => p.Force > 0.5);
            // Never goes back.
            Assert.All(shape.Zip(shape.Skip(1)), p => Assert.True(p.Second.Travel > p.First.Travel - 1e-9));
        }
    }
}

public class EmulationViewModelTests
{
    private readonly EmulationSettings _e = new();
    private readonly List<string> _log = [];
    private readonly TaskCompletionSource _switched = new();

    private EmulationViewModel Create(bool edge = false) => new(_e, edge, t =>
    {
        if (t != EmulationTarget.None)
        {
            _e.Target = t;
        }

        _log.Add($"{t}");
        return _switched.Task;
    }, () => _log.Add("hiding"), () => _log.Add("output"), () => _log.Add("save"));

    [Fact]
    public async Task ShowsPendingTarget()
    {
        var vm = Create();
        Assert.Equal(EmulationTarget.None, vm.Shown);
        Assert.Equal("A", vm.Targets[1].Item2);
        var on = vm.Choose(EmulationTarget.DualShock4);
        // Too early.
        await vm.Choose(EmulationTarget.Xbox360);
        Assert.Equal((true, EmulationTarget.DualShock4), (vm.IsSwitching, vm.Shown));
        _switched.SetResult();
        await on;
        Assert.Equal(["DualShock4"], _log);
        // Failed to start.
        Assert.Equal(EmulationTarget.None, vm.Shown);
        vm.Update(EmulationTarget.None, "emulation.TheDriverIsBeingChanged");
        Assert.Equal("emulation.TheDriverIsBeingChanged", vm.Problem);
        vm.Update(EmulationTarget.DualShock4, "");
        Assert.Equal((EmulationTarget.DualShock4, "", "✕"), (vm.Shown, vm.Problem, vm.Targets[1].Item2));
        Assert.Equal("", vm.Delay);
        vm.Update(EmulationTarget.DualShock4, "", new DelayStats(0.061, 0.158));
        Assert.Equal(Loc.F("emulation.DelayOf", 0.06, 0.16), vm.Delay);
        Assert.True(vm.LooksLikeSony);
    }

    [Fact]
    public void WarnsAboutVisibleController()
    {
        var vm = Create();
        vm.Update(EmulationTarget.DualSense, "");
        Assert.Equal(("", "emulation.TheRealDualSenseIsVisible"), (vm.Error, vm.Problem));
        vm.HideRealController.Value = true;
        vm.Update(EmulationTarget.DualSense, "");
        Assert.Equal("", vm.Problem);
        Assert.Equal(["hiding", "save"], _log);
    }

    [Fact]
    public void RemapAndReset()
    {
        var vm = Create();
        Assert.Equal(("emulation.Standard", 21), (vm.ButtonsState, vm.Buttons.Length));
        Assert.Equal(25, Create(edge: true).Buttons.Length);
        var cross = vm.Buttons.Single(b => b.Name == "✕");
        cross.Target.Value = VirtualButton.B;
        vm.Buttons[1].Turbo.Value = true;
        Assert.Contains("2", vm.ButtonsState);

        var shown = false;
        cross.Target.PropertyChanged += (_, _) => shown = true;
        vm.RestoreButtons.Execute(null);
        Assert.Equal((true, VirtualButton.A, "emulation.Standard"), (shown, cross.Target.Value, vm.ButtonsState));
        // Stored in the new list.
        cross.Target.Value = VirtualButton.Y;
        Assert.Equal(VirtualButton.Y, _e.Mappings.Single(m => m.Source == SourceButton.Cross).Target);
    }

    [Fact]
    public void TurboStaysEnabledWhenUsed()
    {
        Assert.False(Create().UsesTurbo.Value);
        var cross = _e.Mappings.Single(m => m.Source == SourceButton.Cross);
        // Like in an imported profile.
        cross.Turbo = true;
        var vm = Create();
        var row = vm.Buttons.Single(b => b.Source == SourceButton.Cross);

        Assert.Equal((true, true), (vm.UsesTurbo.Value, row.Repeats));
        row.Turbo.Value = false;
        Assert.True(vm.UsesTurbo.Value);
        row.Turbo.Value = true;
        vm.UsesTurbo.Value = false;
        Assert.Equal(
            (false, false, true, "emulation.Standard"), (row.Repeats, row.IsChanged, cross.Turbo, vm.ButtonsState));

        // Without turbo the button is held, with turbo it is pressed repeatedly.
        bool Pauses() => Enumerable.Range(0, 30).Any(_ =>
        {
            Thread.Sleep(5);
            return Core.Emulation.InputMapper.IsReleasedByTurbo(cross, _e);
        });

        Assert.False(Pauses());
        vm.UsesTurbo.Value = true;
        Assert.True(Pauses());
    }

    [Fact]
    public void TriggerIsAppliedImmediately()
    {
        var vm = Create();
        var states = new List<string>();
        vm.PropertyChanged += (_, _) => states.Add(vm.TriggersState);
        vm.LeftTrigger.Type.Value = TriggerEffectType.Weapon;
        Assert.Equal(["save", "output"], _log);
        Assert.Equal(["emulation.TriggersOn"], states);
    }
}

public class TesterViewModelTests
{
    private readonly TesterLayer _layer = new();
    private readonly DeviceProfile _profile = new();
    private ModelTurn _turn = ModelTurn.Tilt;
    private int _sent;

    private TesterViewModel Create() =>
        new(
            _layer,
            _profile,
            new Setting<ModelTurn>(() => _turn, v => _turn = v),
            new LinkChartViewModel(new()),
            () => _sent++);

    private static InputState At(
        double ms,
        Buttons buttons = Buttons.None) =>
            new()
            {
                ReceivedTicks = 1 + (long)(ms * Stopwatch.Frequency / 1000),
                Buttons = buttons,
                LeftX = 255,
                LeftY = 128
            };

    [Fact]
    public void DetectsButtonBounce()
    {
        var vm = Create();
        foreach (var (ms, b) in new[]
        {
            (0, Buttons.Cross),
            (100, Buttons.None),
            (110, Buttons.Cross),
            (200, Buttons.None),
            (400, Buttons.Cross),
            (500, Buttons.None)
        })
        {
            vm.Feed(At(ms, b), null);
        }

        vm.Update(At(500, Buttons.Cross | Buttons.L1), null);
        Assert.Contains("Cross:3", vm.Log);
        Assert.Single(vm.Log.Split('\n'), l => l.Contains('⚠'));
        Assert.Contains("✕", vm.Pressed);
        Assert.Contains("L1", vm.Pressed);
        vm.ClearLog.Execute(null);
        Assert.Equal("", vm.Log);
    }

    [Fact]
    public void StopResetsView()
    {
        var vm = Create();
        vm.LeftMotor.Value = 200;
        vm.RightTrigger.Type.Value = TriggerEffectType.Weapon;
        Assert.Equal(((byte?)200, TriggerEffectType.Weapon, 2), (_layer.RumbleLeft, _layer.RightTrigger!.Type, _sent));
        var before = _layer.RightTrigger;

        vm.RightTrigger.Parameters[0].Value.Value = 5;
        // The output thread may still be reading the old one.
        Assert.NotSame(before, _layer.RightTrigger);
        vm.StopEverything.Execute(null);
        Assert.Equal(
            (null, null, 0d, TriggerEffectType.Off),
            (_layer.RumbleLeft, _layer.RightTrigger, vm.LeftMotor.Value, vm.RightTrigger.Type.Value));
    }

    [Fact]
    public void SquareTogglesTurnMode()
    {
        var vm = Create();
        vm.SwitchTurn();
        Assert.Equal(ModelTurn.Stick, _turn);
        vm.Turn.Value = ModelTurn.None;
        vm.SwitchTurn();
        Assert.Equal(ModelTurn.Tilt, _turn);
    }

    [Fact]
    public void CalibrationRestartsMeasurement()
    {
        _profile.LeftStick.Calibration.IsCalibrated = true;
        _profile.LeftStick.Calibration.CenterX = 140;
        var vm = Create();
        var raw = vm.Left(new InputState { LeftX = 140, LeftY = 128 });

        for (var i = 0; i < 80; i++)
        {
            vm.Feed(
                new InputState
                {
                    LeftX = (byte)(128 + 120 * Math.Cos(i * 0.1)),
                    LeftY = (byte)(128 + 120 * Math.Sin(i * 0.1))
                },
                null);
        }

        Assert.True(vm.LeftGate.Visited > 0);
        vm.Calibrated.Value = true;
        Assert.Equal(0, vm.LeftGate.Visited);
        Assert.True(raw.x > 0.05);
    }
}

public class InfoViewModelTests
{
    private static InfoViewModel Create(
        Func<byte, byte, byte[]?> command, bool bluetooth = false, Func<byte, byte[]?>? feature = null) =>
        new(
            [new("info.Model", "DualSense")],
            [],
            false,
            bluetooth,
            null,
            new(command, () => null, feature ?? (_ => null)));

    [Fact]
    public async Task ExplainsMissingBluetoothSound()
    {
        var vm = Create((_, _) => null, bluetooth: true);
        await vm.Load();
        Assert.Empty(vm.Factory);
        Assert.Equal(
            ("info.TheControllerDidNotAnswerThese", "info.TheControllerDidNotAnswerThese"),
            (vm.FactoryNote, vm.UsageNote));
    }

    [Fact]
    public async Task SerialNumbersAreMarked()
    {
        var vm = Create((_, _) => new byte[60]);
        await vm.Load();
        Assert.Equal("", vm.FactoryNote);
        Assert.Contains(vm.Factory, r => r is { Name: "info.SerialNumber", IsSecret: true });
        Assert.Contains(vm.Factory, r => r is { Name: "info.BatteryVoltage", IsSecret: false });
    }

    [Fact]
    public async Task SendsOnlyReadCommands()
    {
        var sent = new List<(byte, byte)>();
        var vm = Create((d, a) =>
        {
            sent.Add((d, a));
            return [1, 2];
        }, feature: id => [id]);

        foreach (var text in new[] { "1 1 1", "x", "12 1", "3 1", "2 6" })
        {
            vm.CommandText = text;
            await vm.RunCommand.ExecuteAsync();
        }

        Assert.Equal([(2, 6)], sent);
        Assert.Equal("00: 01 02", vm.Answer);
        await vm.ReadReport.ExecuteAsync();
        Assert.Equal("00: 20", vm.Answer);
    }

    [Fact]
    public void LiveValuesFollowInput()
    {
        var vm = Create((_, _) => null);
        vm.Update(
            new InputState { IsFullReport = true, BatteryPercent = 45, Charging = ChargingState.Charging }, "", 250);
        Assert.Equal(("45%", "-"), (vm.Charge, vm.Color));
        Assert.Contains(new InfoRow("info.Power", "info.Charging"), vm.Live);
    }
}

public class HomeViewModelTests
{
    [Fact]
    public void ClosedTipStaysHidden()
    {
        var p = new DeviceProfile();
        var knows = false;
        var time = 0.0;

        HomeViewModel Create() => new(p, new Setting<bool>(() => knows, v => knows = v), () => time);

        var vm = Create();
        Assert.True(vm.NeedsHint);
        vm.MarkMenuUsed();
        Assert.True(knows && !vm.NeedsHint);

        var facts = new HomeViewModel.Facts(
            "DualSense", EmulationTarget.None, "DualSense", true, false, false, LightSource.Usual, "White");
        var low = new InputState
        {
            IsFullReport = true,
            BatteryPercent = 5,
            Charging = ChargingState.Discharging,
            LeftX = 128,
            LeftY = 128,
            RightX = 128,
            RightY = 128
        };
        vm.Update(low, facts);
        Assert.True(vm.LowBattery.IsOpen && !vm.TwoControllers.IsOpen && !vm.Drift.IsOpen && vm.HasBattery);
        Assert.Equal(
            ("home.SoundIsSilent", "lighting.SolidColor", "5%", 5),
            (vm.Sound, vm.Light, vm.Battery, vm.BatteryPercent));
        Assert.Equal((false, "games.Usual"), (vm.HasProfiles, vm.Profile));

        p.Games.Add(new GameProfile { Id = "race", Name = "Race" });
        p.ActiveGame = "race";
        low.Charging = ChargingState.Charging;
        vm.Update(
            low,
            facts with { Emulation = EmulationTarget.Xbox360, Light = LightSource.Charging, SoundPlays = true });
        Assert.True(!vm.LowBattery.IsOpen && vm.TwoControllers.IsOpen);
        Assert.Equal((true, "Race"), (vm.HasProfiles, vm.Profile));
        Assert.Equal(("home.SoundPlays", "lighting.ChargingEffect"), (vm.Sound, vm.Light));

        for (time = 0; time < 10; time += 0.2)
        {
            vm.Update(new InputState { LeftX = 143, LeftY = 128, RightX = 128, RightY = 128 }, facts);
        }

        Assert.True(vm.Drift.IsOpen);
        vm.Drift.Close();
        vm = Create();

        for (time = 0; time < 10; time += 0.2)
        {
            vm.Update(new InputState { LeftX = 143, LeftY = 128, RightX = 128, RightY = 128 }, facts);
        }

        Assert.False(vm.Drift.IsOpen);
    }
}
