// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public class SettingsViewModelTests
{
    [Fact]
    public void EditSavesAndNotifiesOnce()
    {
        var l = new LightingSettings();
        var saves = 0;
        var changes = 0;
        var vm = new LightingViewModel(
            l, new ChargingSettings(), new Setting<bool>(() => false, _ => { }), () => saves++);
        vm.Speed.PropertyChanged += (_, _) => changes++;
        vm.Speed.Value = 2;
        vm.Speed.Value = 2;
        Assert.Equal((2d, 1, 1), (l.Speed, saves, changes));
    }

    [Fact]
    public void LightingShowsOnlyUsedSettings()
    {
        var l = new LightingSettings();
        var vm = new LightingViewModel(l, new ChargingSettings(), new Setting<bool>(() => false, _ => { }), () => { });
        var announced = false;
        vm.PropertyChanged += (_, _) => announced = true;
        vm.Mode.Value = LightMode.TwoColors;
        Assert.True(announced && vm.UsesColor && vm.UsesColor2 && vm.UsesSpeed);
        vm.Mode.Value = LightMode.Off;
        Assert.False(vm.UsesColor || vm.UsesColor2 || vm.UsesSpeed || vm.UsesBrightness);

        vm.PlayerLeds.Value = (PlayerLedMode.Player, 3);
        Assert.Equal((PlayerLedMode.Player, 3), (l.PlayerLedMode, l.PlayerNumber));
        vm.PlayerLeds.Value = (PlayerLedMode.Custom, 0);
        Assert.Equal((true, 3), (vm.UsesCustomLeds, l.PlayerNumber));
        l.CustomPlayerLeds = 0b00100;
        vm.CustomLeds[0].IsOn.Value = true;
        vm.CustomLeds[2].IsOn.Value = false;
        Assert.Equal(0b00001, l.CustomPlayerLeds);
    }

    [Fact]
    public void UnsetVolumeHasNoNumber()
    {
        var a = new AudioSettings();
        var vm = new SoundViewModel(a, new LightingSettings(), false, () => { });
        Assert.Equal("not changed", vm.Speaker.Text);
        Assert.Null(a.Speaker);
        vm.Speaker.Level.Value = 0.7;
        Assert.Equal((0.7, "70%"), (a.Speaker, vm.Speaker.Text));
        Assert.Null(a.Headphones);
    }

    [Fact]
    public void TransparencyNeedsAcrylic()
    {
        var settings = new AppSettings();
        var applied = 0;
        var vm = new SettingsViewModel(
            settings, () => { }, () => { }, _ => { }, () => applied++, () => { }, () => { }, () => { });
        Assert.True(vm.HasAcrylic);

        vm.AcrylicClarity.Value = 0.8;
        Assert.Equal(0.8, settings.AcrylicClarity);
        Assert.Equal(1, applied);

        vm.Backdrop.Value = SettingsViewModel.Mica;
        Assert.False(vm.HasAcrylic);
        vm.Backdrop.Value = SettingsViewModel.Acrylic;
        vm.SimpleMode.Value = true;
        Assert.False(vm.HasAcrylic);
    }

    [Fact]
    public void DemoControllersStartWithDefaults()
    {
        var settings = new AppSettings();
        var connected = 0;
        var vm = new SettingsViewModel(
            settings, () => { }, () => { }, _ => { }, () => { }, () => { }, () => { }, () => connected++);
        vm.DemoPads.Value = 2;
        Assert.Empty(vm.OwnDemoPads);

        vm.DemoPads.Value = DemoPadSettings.Own;
        Assert.Equal([false, true], vm.OwnDemoPads.Select(p => p.IsBluetooth.Value));
        Assert.Equal(2, connected);

        // The change applies without reconnecting.
        vm.OwnDemoPads[0].Battery.Value = 0.15;
        Assert.Equal((15, 2), (settings.OwnDemoPads[0].Battery, connected));
        Assert.Equal(75, DemoPadSettings.Usual[0].Battery);
        vm.OwnDemoPads[0].Color.Value = "00";
        Assert.Equal(3, connected);

        vm.AddDemoPad();
        vm.AddDemoPad();
        // Exceeds the limit.
        vm.AddDemoPad();
        Assert.Equal((4, false), (vm.OwnDemoPads.Length, vm.CanAddDemoPad));
        vm.RemoveDemoPad(0);
        Assert.Equal((3, true), (vm.OwnDemoPads.Length, vm.OwnDemoPads[0].IsBluetooth.Value));
    }
}

public class SoftwareCalibrationViewModelTests
{
    private static void Rest(SoftwareCalibrationViewModel vm, int reports)
    {
        for (var i = 0; i < reports; i++)
        {
            vm.Feed(new InputState { LeftX = 140, LeftY = 118, RightX = 120, RightY = 130 });
        }
    }

    [Fact]
    public void ButtonCountsOncePerPress()
    {
        var presses = new PressBuffer();

        void Hold(Buttons b) => presses.Feed(new InputState { Buttons = b });

        // Still held from the press that opened the dialog.
        Hold(Buttons.Cross);
        Assert.Equal(Buttons.None, presses.Drain());
        Hold(Buttons.None);
        Hold(Buttons.Cross | Buttons.Square);
        Hold(Buttons.Cross);
        Hold(Buttons.None);
        Assert.Equal((Buttons.Cross | Buttons.Square, Buttons.None), (presses.Drain(), presses.Drain()));
        Hold(Buttons.Circle);
        Assert.Equal(Buttons.Circle, presses.Drain());
    }

    [Fact]
    public void HalfCircleIsNotEnough()
    {
        var edge = new CircularityMeter();
        for (var i = 0; i < 360; i++)
        {
            edge.Feed(0.55 * Math.Cos(i * Math.PI / 180), 0.55 * Math.Sin(i * Math.PI / 180));
        }

        Assert.Equal(0, SoftwareCalibrationViewModel.GetCoverage(edge));
        for (var i = 0; i < 180; i++)
        {
            edge.Feed(0.95 * Math.Cos(i * Math.PI / 180), 0.95 * Math.Sin(i * Math.PI / 180));
        }

        Assert.InRange(SoftwareCalibrationViewModel.GetCoverage(edge), 0.5, 0.6);
        for (var i = 180; i < 360; i++)
        {
            edge.Feed(0.95 * Math.Cos(i * Math.PI / 180), 0.95 * Math.Sin(i * Math.PI / 180));
        }

        Assert.Equal(1, SoftwareCalibrationViewModel.GetCoverage(edge));
    }

    [Fact]
    public void StickCalibrationSteps()
    {
        var p = new DeviceProfile();
        var saves = 0;
        var resets = 0;
        var vm = new SoftwareCalibrationViewModel(
            p, () => new InputState { L2 = 7, R2 = 250 }, () => resets++, () => saves++);
        Assert.False(vm.IsMeasured);

        vm.StepCommand.Execute(null);
        Assert.Equal((CalibrationStep.Center, false), (vm.Stage, vm.CanGoOn));
        // Too early, nothing measured.
        vm.StepCommand.Execute(null);
        Assert.Equal(CalibrationStep.Center, vm.Stage);
        Rest(vm, 200);
        // Touched, so it starts again.
        vm.Feed(new InputState { LeftX = 200, LeftY = 118, RightX = 120, RightY = 130 });
        Rest(vm, 200);
        Assert.False(vm.CanGoOn);
        Rest(vm, 60);
        vm.StepCommand.Execute(null);
        Assert.Equal((CalibrationStep.Range, false), (vm.Stage, vm.CanGoOn));
        // The sticks have not been rotated.
        vm.StepCommand.Execute(null);
        Assert.Equal(CalibrationStep.Range, vm.Stage);

        for (var i = 0; i < 720; i++)
        {
            var x = Math.Cos(i * Math.PI / 180);
            var y = Math.Sin(i * Math.PI / 180);
            vm.Feed(new InputState
            {
                LeftX = (byte)(140 + 100 * x),
                LeftY = (byte)(118 + 100 * y),
                RightX = (byte)(120 + 110 * x),
                RightY = (byte)(130 + 110 * y)
            });
        }

        var shown = false;
        vm.Left.Algorithm.PropertyChanged += (_, _) => shown = true;
        Assert.Equal(0, saves);
        vm.StepCommand.Execute(null);
        Assert.Equal((true, 1, 2), (vm.IsMeasured, saves, resets));
        Assert.True(shown && p.LeftStick.Calibration.IsCalibrated && p.RightStick.Calibration.IsCalibrated);
        Assert.Equal((140d, 120d), (p.LeftStick.Calibration.CenterX, p.RightStick.Calibration.CenterX));
        Assert.Equal(CalibrationAlgorithm.Hybrid, vm.Left.Algorithm.Value);
        Assert.StartsWith("Calibrated", vm.Progress);
        Assert.True(vm.IsCalibrated && vm.SameSticks.Value && !vm.IsMeasuring);
        var (before, after) = StickQuality.Compare(p.LeftStick);
        // 12.5 and 9.5 of 127.5.
        Assert.InRange(before.Center, 10, 14);
        Assert.InRange(before.Circle, 10, 30);
        Assert.True(after is { Center: < 1, Circle: < 2 }, $"{after}");

        vm.ResetCommand.Execute(null);
        Assert.Equal((false, CalibrationAlgorithm.None), (p.LeftStick.Calibration.IsCalibrated, p.LeftStick.Algorithm));
        Assert.StartsWith("Not calibrated yet.", vm.Progress);
        Assert.False(vm.IsMeasured);
    }

    [Fact]
    public void TriggerCalibrationSteps()
    {
        var p = new DeviceProfile();
        var saves = 0;
        var vm = new SoftwareCalibrationViewModel(p, () => new InputState(), () => { }, () => saves++);
        var t = vm.Triggers;

        void Hold(byte l2, byte r2, int reports = 300) { for (var i = 0; i < reports; i++)
            vm.Feed(new InputState { L2 = l2, R2 = r2 }); }

        t.Start();
        // Still held.
        Hold(200, 0);
        Assert.False(t.CanGoOn);
        Hold(7, 3);
        t.Continue();
        Assert.Equal((TriggerStage.Pressed, false), (t.Stage, t.CanGoOn));
        Hold(240, 3, 5);
        // Not released yet.
        Assert.False(t.IsDone(false));
        Hold(7, 30, 5);
        Hold(7, 3, 5);
        // R2 was only touched slightly.
        Assert.Equal((true, false), (t.IsDone(false), t.IsDone(true)));
        Hold(7, 250, 5);
        Hold(7, 3, 5);
        Assert.Equal(0, saves);
        t.Continue();
        Assert.Equal((TriggerStage.Result, true, true), (t.Stage, saves > 0, vm.IsMeasured));
        Assert.InRange(p.LeftTrigger.RawMin, 7, 10);
        Assert.InRange(p.RightTrigger.RawMax, 245, 250);

        vm.ResetCommand.Execute(null);
        Assert.Equal((0d, 255d, false), (p.LeftTrigger.RawMin, p.RightTrigger.RawMax, vm.IsMeasured));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MeasuresDeadZone(bool same)
    {
        var p = new DeviceProfile { SameSticks = same };
        p.LeftStick.DeadzoneType = DeadzoneType.None;
        p.LeftStick.InnerDeadzone = 0.3;
        p.RightStick.InnerDeadzone = 0.3;
        var vm = new SoftwareCalibrationViewModel(p, () => new InputState(), () => { }, () => { });
        var z = vm.Deadzones;

        void Hold(byte lx, byte ly, byte rx, byte ry, int reports = 250) { for (var i = 0; i < reports; i++)
            vm.Feed(new InputState { LeftX = lx, LeftY = ly, RightX = rx, RightY = ry }); }

        z.Start();
        // Not pushed before, so it may be held.
        Hold(150, 128, 128, 128);
        Assert.Equal((0, 0d), (z.Left.Seen, z.Left.Farthest));
        Hold(0, 128, 0, 128, 20);
        Assert.True(z.Left.IsAway);
        // On the way back.
        Hold(60, 128, 60, 128, 20);
        Hold(118, 128, 128, 128);
        Assert.Equal((0b0001, false), (z.Left.Seen, z.CanGoOn));
        Hold(255, 128, 255, 128, 20);
        Hold(141, 128, 131, 128);
        Hold(128, 0, 128, 0, 20);
        Hold(128, 120, 128, 126);
        z.Continue();
        Assert.Equal((DeadzoneStage.Release, "↓"), (z.Stage, z.Left.Left));
        Hold(128, 255, 128, 255, 20);
        Hold(128, 134, 128, 129);
        z.Continue();
        Assert.Equal(DeadzoneStage.Result, z.Stage);
        // The largest resting offset was 0.106.
        Assert.InRange(p.LeftStick.InnerDeadzone, 0.12, 0.15);
        Assert.InRange(p.RightStick.InnerDeadzone, same ? 0.12 : 0.03, same ? 0.15 : 0.06);
        Assert.Equal(DeadzoneType.ScaledRadial, p.LeftStick.DeadzoneType);
        Assert.Equal((0d, 0d), StickProcessor.Process(141, 128, p.LeftStick));

        z.Start();
        z.Cancel();
        Assert.InRange(p.LeftStick.InnerDeadzone, 0.12, 0.15);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ManualDeadZone(bool same)
    {
        var p = new DeviceProfile { SameSticks = same };
        p.LeftStick.DeadzoneType = DeadzoneType.None;
        p.LeftStick.InnerDeadzone = 0.1;
        p.RightStick.InnerDeadzone = 0.1;
        var z = new SoftwareCalibrationViewModel(p, () => new InputState(), () => { }, () => { }).Deadzones;

        z.StartManual();
        z.ManualLeft.Value = 0.2;
        z.Nudge(1);
        // Independent of each other.
        Assert.Equal((0.205, 0.1), (z.ManualLeft.Value, z.ManualRight.Value));
        z.Cancel();
        z.Continue();
        // Not applied until confirmed.
        Assert.Equal((0.1, DeadzoneType.None), (p.LeftStick.InnerDeadzone, p.LeftStick.DeadzoneType));

        z.StartManual();
        Assert.Equal(0.1, z.ManualLeft.Value);
        z.Nudge(-100);
        Assert.Equal(0, z.ManualLeft.Value);
        z.Nudge(5);
        z.Continue();
        Assert.Equal(
            (0.025, 0.1, DeadzoneType.ScaledRadial),
            (p.LeftStick.InnerDeadzone, p.RightStick.InnerDeadzone, p.LeftStick.DeadzoneType));
        Assert.False(p.SameSticks);
    }

    [Fact]
    public void EqualDeadZonesStayLinked()
    {
        var p = new DeviceProfile { SameSticks = true };
        var z = new SoftwareCalibrationViewModel(p, () => new InputState(), () => { }, () => { }).Deadzones;

        z.StartManual();
        z.ManualLeft.Value = 0.15;
        z.ManualRight.Value = 0.15;
        z.Continue();
        Assert.Equal((0.15, 0.15, true), (p.LeftStick.InnerDeadzone, p.RightStick.InnerDeadzone, p.SameSticks));
    }

    [Fact]
    public void DpadChangesDeadZone()
    {
        const double step = DeadzoneCalibrationViewModel.Step;
        var p = new DeviceProfile();
        p.LeftStick.InnerDeadzone = p.RightStick.InnerDeadzone = 0.1;
        var z = new SoftwareCalibrationViewModel(p, () => new InputState(), () => { }, () => { }).Deadzones;

        z.StartManual();
        // Already held.
        z.SetHeld(Buttons.R1 | Buttons.DPadUp, 0);
        z.SetHeld(Buttons.None, 0.1);
        Assert.Equal((0, 0.1), (z.Chosen, z.ManualLeft.Value));

        z.SetHeld(Buttons.DPadUp, 0.2);
        // Still the same press.
        z.SetHeld(Buttons.DPadUp, 0.3);
        z.SetHeld(Buttons.R1, 0.4);
        z.SetHeld(Buttons.R1 | Buttons.DPadDown, 0.5);
        Assert.Equal(1, z.Chosen);
        Assert.Equal(0.1 + step, z.ManualLeft.Value, 9);
        Assert.Equal(0.1 - step, z.ManualRight.Value, 9);

        // Using the slider.
        z.ManualLeft.Value = 0.3;
        Assert.Equal(0, z.Chosen);
    }

    [Fact]
    public void CornerNeedsReturn()
    {
        var watch = new CornerWatch();

        void Hold(double x, double y) { for (var i = 0; i < 100; i++) watch.Feed(x, y); }

        watch.Begin(-1, -1);
        Hold(0.1, 0.05);
        // The wrong corner.
        Hold(0.8, 0.8);
        Assert.Equal(CornerStage.Push, watch.Stage);
        Hold(-0.7, -0.7);
        Assert.Equal(CornerStage.LetGo, watch.Stage);
        Hold(0.08, 0.06);
        Assert.Equal(CornerStage.Done, watch.Stage);
    }
}

public class ResponseTests
{
    [Fact]
    public void GraphShowsOutput()
    {
        var s = new StickSettings
        {
            DeadzoneType = DeadzoneType.ScaledRadial,
            InnerDeadzone = 0.1,
            OuterDeadzone = 0.9,
            InvertX = true,
            CircleToSquare = true
        };
        var stick = new StickViewModel(s, () => { });
        Assert.Equal((0d, 0d), (stick.Response(0), stick.Response(0.09)));
        Assert.Equal(0.5, stick.Response(0.5), 6);
        Assert.Equal(1, stick.Response(0.95), 6);
        Assert.InRange(stick.Tilt(255, 255), 0.999, 1);
        Assert.InRange(stick.Tilt(128, 127), 0, 0.01);

        byte raw = 20;
        var t = new TriggerSettings { RawMin = 20, RawMax = 220, Deadzone = 0.2, OuterDeadzone = 1 };
        var trigger = new TriggerViewModel("L2", t, () => raw, () => { });
        Assert.Equal((0d, 0d), (trigger.Pressed, trigger.Response(0.1)));
        raw = 140;
        Assert.Equal(0.6, trigger.Pressed, 6);
        Assert.Equal(StickProcessor.ProcessTrigger(raw, t), trigger.Response(trigger.Pressed), 6);
    }

    [Fact]
    public void CancelChangesNothing()
    {
        var p = new DeviceProfile();
        p.LeftStick.Calibration.IsCalibrated = true;
        p.LeftStick.Calibration.CenterX = 131;
        var vm = new SoftwareCalibrationViewModel(p, () => new InputState(), () => { }, () => { });
        vm.StepCommand.Execute(null);
        Assert.True(vm.IsMeasuring);

        var told = false;
        vm.PropertyChanged += (_, _) => told = true;
        vm.CancelCommand.Execute(null);
        Assert.Equal((false, true, true, 131d), (vm.IsMeasuring, told, vm.IsMeasured, p.LeftStick.Calibration.CenterX));
    }
}

public sealed class CalibrationBackupTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;
    private string File => Path.Combine(_folder, "saved.json");

    public void Dispose() => Directory.Delete(_folder, true);

    private SoftwareCalibrationViewModel Create(DeviceProfile p, string key = "AA:BB") =>
        new(p, () => new InputState(), () => { }, () => { }, new CalibrationBackups(Path.Combine(_folder, "b")), key)
        {
            PickSavePath = _ => Task.FromResult<string?>(File),
            PickFileToOpen = () => Task.FromResult<string?>(File),
        };

    private static DeviceProfile Calibrated()
    {
        var p = new DeviceProfile();
        p.LeftStick.Calibration.IsCalibrated = true;
        p.LeftStick.Calibration.CenterX = 134;
        p.RightStick.Calibration.CenterX = 120;
        p.LeftStick.Algorithm = CalibrationAlgorithm.Hybrid;
        p.LeftStick.InnerDeadzone = 0.11;
        p.LeftTrigger.RawMin = 9;
        p.SameSticks = false;

        return p;
    }

    [Fact]
    public void UndoReset()
    {
        var p = Calibrated();
        var stick = p.LeftStick;
        var vm = Create(p);
        Assert.Empty(vm.Backups);
        // Creates a backup automatically.
        vm.ResetCommand.Execute(null);
        Assert.Equal((1, 127.5, 0), (vm.Backups.Count, p.LeftStick.Calibration.CenterX, vm.SelectedBackup));

        var shown = false;
        vm.Left.InnerDeadzone.PropertyChanged += (_, _) => shown = true;
        vm.L2.Deadzone.Value = 0.3;
        vm.Restore.Execute(null);
        // Emulation keeps using the same object.
        Assert.Same(stick, p.LeftStick);
        Assert.Equal(
            (134d, 120d, 0.11, 9d),
            (stick.Calibration.CenterX, p.RightStick.Calibration.CenterX, stick.InnerDeadzone, p.LeftTrigger.RawMin));
        Assert.True(shown && vm.IsCalibrated && p.LeftTrigger.Deadzone == 0);

        vm.Backup.Execute(null);
        Assert.Single(vm.Backups);
        Assert.Contains("already exists", vm.BackupMessage);
        vm.Left.Sensitivity.Value = 1.4;
        vm.Backup.Execute(null);
        Assert.Equal((2, 1), (vm.Backups.Count, vm.SelectedBackup));
    }

    [Fact]
    public async Task ExportAndImport()
    {
        var from = Create(Calibrated());
        from.Backup.Execute(null);
        await ((AsyncRelayCommand)from.Export).ExecuteAsync();
        // The address is not stored.
        Assert.DoesNotContain("AA:BB", System.IO.File.ReadAllText(File));

        var p = new DeviceProfile();
        var other = new CalibrationBackups(Path.Combine(_folder, "other"));
        var added = other.Import(File, "AA:BB", true, out var foreign);
        Assert.False(foreign);
        added.Software!.ApplyTo(p);
        Assert.Equal((134d, 0.11), (p.LeftStick.Calibration.CenterX, p.LeftStick.InnerDeadzone));
        other.Import(File, "CC:DD", true, out foreign);
        Assert.True(foreign);
        // Hardware calibration has a separate list.
        Assert.Empty(other.Load("AA:BB"));
        Assert.Throws<CalibrationException>(() => other.Import(File, "AA:BB", false, out _));
    }

    [Theory]
    [InlineData("hello")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"Values\":[1,2,3]}")]
    [InlineData("{\"Values\":null}")]
    [InlineData("{\"Software\":{\"LeftStick\":null}}")]
    [InlineData("{\"Software\":{\"LeftStick\":{\"Calibration\":{\"RadialCentered\":[1]}}}}")]
    public void RejectsWrongFile(string text)
    {
        System.IO.File.WriteAllText(File, text);
        var store = new CalibrationBackups(Path.Combine(_folder, "b"));

        foreach (var software in new[] { true, false })
        {
            Assert.Throws<CalibrationException>(() => store.Import(File, "AA:BB", software, out _));
        }

        Assert.Empty(store.Load("AA:BB"));
    }
}

public class SameSticksTests
{
    private static SoftwareCalibrationViewModel Of(DeviceProfile p) =>
        new(p, () => new InputState(), () => { }, () => { });

    [Fact]
    public void LinkedSticks()
    {
        var p = new DeviceProfile();
        p.RightStick.Calibration.CenterX = 120;
        var vm = Of(p);
        Assert.True(vm.SameSticks.Value);
        vm.Left.Sensitivity.Value = 1.5;
        vm.Left.InvertY.Value = true;
        Assert.Equal(
            (1.5, true, 120d), (p.RightStick.Sensitivity, p.RightStick.InvertY, p.RightStick.Calibration.CenterX));

        // And vice versa.
        vm.Right.Curve.Value = ResponseCurve.SCurve;
        Assert.Equal((ResponseCurve.SCurve, 127.5), (p.LeftStick.Curve, p.LeftStick.Calibration.CenterX));

        vm.SameSticks.Value = false;
        vm.Left.Sensitivity.Value = 0.8;
        Assert.Equal(1.5, p.RightStick.Sensitivity);
        vm.SameSticks.Value = true;
        Assert.Equal(0.8, p.RightStick.Sensitivity);
    }

    [Fact]
    public void KeepsDifferentStickSettings()
    {
        var p = new DeviceProfile();
        p.RightStick.Curve = ResponseCurve.SCurve;
        var vm = Of(p);
        Assert.False(vm.SameSticks.Value);
        vm.Left.Sensitivity.Value = 1.5;
        Assert.Equal((ResponseCurve.SCurve, 1d), (p.RightStick.Curve, p.RightStick.Sensitivity));
    }
}

public class StickRestTests
{
    [Fact]
    public void PlayerNumberKeepsEffect()
    {
        var o = new OutputState();
        o.PlayerLeds = 0b01010;
        Core.Emulation.EmulationSession.ShowPlayer(o, 0);
        Assert.Equal(0b01010, o.PlayerLeds);
        o.HasPlayerNumber = true;
        Core.Emulation.EmulationSession.ShowPlayer(o, 1);
        Assert.Equal(OutputReportBuilder.PlayerPattern(2), o.PlayerLeds);
    }

    [Fact]
    public void IgnoresHeldStick()
    {
        var rest = new StickRest();

        void Hold(double x, double from) { for (var t = 0.0; t <= 6; t += 0.2) rest.Step(x, 0, from + t); }

        Hold(0.02, 0);
        Assert.False(rest.IsOff);
        Hold(0.8, 10);
        Assert.False(rest.IsOff);

        for (var t = 0.0; t < 6; t += 0.2)
        {
            rest.Step(0.15 + 0.1 * Math.Sin(t * 5), 0, 20 + t);
        }

        Assert.False(rest.IsOff);
        Hold(0.1, 30);
        Assert.True(rest.IsOff);
        rest.Step(0.9, 0, 40);
        // The hint does not flash during a game.
        Assert.True(rest.IsOff);
        Hold(0.02, 50);
        Assert.False(rest.IsOff);
    }
}

public sealed class HardwareCalibrationViewModelTests : IDisposable
{
    private readonly FakeController _pad = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
    private int _circleResets;
    private bool _agree = true;

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, true);
        }
    }

    private HardwareCalibrationViewModel Create() =>
        new(
            new HardwareCalibration(_pad, false, new object(), _ => { }),
            new CalibrationBackups(_folder),
            "AA:BB",
            () => _circleResets++,
            _ => { })
        {
            Confirm = (_, _, _) => Task.FromResult(_agree),
        };

    private async Task<HardwareCalibrationViewModel> Ready()
    {
        var vm = Create();
        await vm.Check(_ => null);
        Assert.Equal(StatusKind.Success, vm.Status.Kind);
        _pad.Log.Clear();

        return vm;
    }

    private IEnumerable<string> Steps => _pad.Log.Where(l => l.StartsWith("82:"));

    private static bool[] Enabled(HardwareCalibrationViewModel vm) =>
        [.. new[] { vm.SaveCommand, vm.RestoreCommand, vm.BackupCommand }.Select(c => c.CanExecute(null)), vm.CanStart];

    [Fact]
    public async Task DisabledUntilChecked()
    {
        var vm = Create();
        Assert.DoesNotContain(true, Enabled(vm));
        await vm.Check(_ => "Could not read the firmware version.");
        Assert.Equal(StatusKind.Warning, vm.Status.Kind);
        Assert.DoesNotContain(true, Enabled(vm));

        vm = Create();
        await vm.Check(_ => throw new IOException("cable"));
        Assert.Equal(StatusKind.Error, vm.Status.Kind);
        Assert.DoesNotContain(true, Enabled(vm));
    }

    [Fact]
    public async Task HardwareStepsEndWithSave()
    {
        var vm = await Ready();
        await vm.Start();
        // Creates a backup first.
        Assert.Single(new CalibrationBackups(_folder).Load("AA:BB"));

        for (var corner = 0; corner < 4; corner++)
        {
            Assert.Equal((HardwareStage.Center, corner), (vm.Stage, vm.Corner));
            Assert.DoesNotContain(true, Enabled(vm));
            await vm.Continue();
        }

        Assert.Equal(HardwareStage.Range, vm.Stage);
        await vm.Continue();
        Assert.Equal((HardwareStage.Check, 1), (vm.Stage, _circleResets));
        Assert.Equal(
            ["82:1,1,1", "82:3,1,1", "82:3,1,1", "82:3,1,1", "82:3,1,1", "82:2,1,1", "82:1,1,2", "82:2,1,2"], Steps);
        await vm.Continue();
        Assert.Equal(HardwareStage.Write, vm.Stage);
        Assert.Empty(_pad.Flash);
        await vm.Continue();
        Assert.Equal(HardwareStage.Saved, vm.Stage);
        Assert.Equal(_pad.Ram, _pad.Flash);
        vm.ConfirmSave();
        Assert.DoesNotContain(false, Enabled(vm));
        Assert.Equal(
            (StatusKind.Success, 1, 0, 6),
            (vm.Status.Kind, vm.Backups.Count, vm.SelectedBackup, vm.RightValues.Length));
    }

    [Fact]
    public async Task CancelRestoresValues()
    {
        var original = (ushort[])_pad.Ram.Clone();
        var vm = await Ready();
        await vm.Start(center: true, range: false);
        await vm.QuickCenter();
        Assert.Equal(HardwareStage.Check, vm.Stage);
        _pad.Ram = [.. original.Select(v => (ushort)(v + 1))];
        // Again, but the controller still returns the first state.
        await vm.Start(center: false, range: true);
        Assert.Equal(HardwareStage.Range, vm.Stage);
        await vm.Undo();
        Assert.Equal(original, _pad.Ram);
        Assert.Equal((HardwareStage.Idle, StatusKind.Info), (vm.Stage, vm.Status.Kind));
        // The running step was completed.
        Assert.Equal("82:2,1,2", Steps.Last());
        Assert.DoesNotContain(false, Enabled(vm));

        await vm.Start(center: false);
        await vm.Continue();
        await vm.Continue();
        _pad.Ram = [.. original.Select(v => (ushort)(v + 1))];
        // Closed instead of saving permanently.
        vm.ConfirmSave();
        Assert.NotEqual(original, _pad.Ram);
        Assert.Empty(_pad.Flash);
    }

    [Fact]
    public async Task CloseEndsStepOnce()
    {
        var original = (ushort[])_pad.Ram.Clone();
        var vm = await Ready();
        await vm.Start(center: false);
        _pad.Ram = [.. original.Select(v => (ushort)(v + 1))];
        await vm.Close();
        // The dialog closes with the page.
        await vm.Undo();
        await vm.Close();
        Assert.Equal(["82:1,1,2", "82:2,1,2"], Steps);
        Assert.Equal(original, _pad.Ram);
        vm = await Ready();
        await vm.Close();
        Assert.Empty(Steps);
    }

    [Fact]
    public async Task SaveNeedsConfirmation()
    {
        var vm = await Ready();
        _agree = false;
        await vm.SaveCommand.ExecuteAsync();
        Assert.Empty(_pad.Flash);
        _agree = true;
        await vm.SaveCommand.ExecuteAsync();
        Assert.Equal(_pad.Ram, _pad.Flash);
        Assert.Equal(StatusKind.Success, vm.Status.Kind);
    }

    [Fact]
    public async Task CloseDuringConfirmationDoesNotSave()
    {
        var answer = new TaskCompletionSource<bool>();
        var vm = new HardwareCalibrationViewModel(
            new HardwareCalibration(_pad, false, new object(), _ => { }),
            new CalibrationBackups(_folder),
            "AA:BB",
            () => { },
            _ => { })
        {
            Confirm = (_, _, _) => answer.Task,
        };
        await vm.Check(_ => null);
        var save = vm.SaveCommand.ExecuteAsync();
        await vm.Close();
        answer.SetResult(true);
        await save;
        Assert.Empty(_pad.Flash);
    }

    [Fact]
    public async Task RestoresBackup()
    {
        var original = (ushort[])_pad.Ram.Clone();
        var vm = await Ready();
        // Creates the backup.
        await vm.Start(range: false);
        await vm.QuickCenter();
        vm.ConfirmSave();
        _pad.Ram = [.. original.Select(v => (ushort)(v + 1))];
        await vm.RestoreCommand.ExecuteAsync();
        Assert.Equal(original, _pad.Ram);
        Assert.Equal(2, vm.Backups.Count);
        Assert.Equal(0, vm.SelectedBackup);
    }

    [Fact]
    public async Task ErrorEndsStep()
    {
        var vm = await Ready();
        await vm.Start(range: false);
        await vm.QuickCenter();
        vm.ConfirmSave();
        _pad.RejectWrites = true;
        _pad.Ram = [.. _pad.Ram.Select(v => (ushort)(v + 1))];
        await vm.RestoreCommand.ExecuteAsync();
        Assert.Equal(StatusKind.Error, vm.Status.Kind);
        // Can be retried.
        Assert.DoesNotContain(false, Enabled(vm));
    }

    [Fact]
    public async Task ManualBackupRoundTrip()
    {
        var file = Path.Combine(Directory.CreateDirectory(_folder).FullName, "my.json");

        HardwareCalibrationViewModel For(string key) => new(
            new HardwareCalibration(_pad, false, new object(), _ => { }),
            new CalibrationBackups(_folder),
            key,
            () => { },
            _ => { })
        {
            PickSavePath = _ => Task.FromResult<string?>(file),
            PickFileToOpen = () => Task.FromResult<string?>(file),
        };

        var vm = For("AA:BB");
        // Not checked yet.
        Assert.False(vm.BackupCommand.CanExecute(null));
        await vm.Check(_ => null);
        await vm.BackupCommand.ExecuteAsync();
        await vm.BackupCommand.ExecuteAsync();
        Assert.Single(vm.Backups);
        await vm.ExportCommand.ExecuteAsync();

        var before = _pad.Ram.ToArray();

        _pad.Ram = [.. _pad.Ram.Select(v => (ushort)(v + 1))];
        var other = For("CC:DD");
        await other.Check(_ => null);
        await other.BackupCommand.ExecuteAsync();
        await other.ImportCommand.ExecuteAsync();
        Assert.Equal((StatusKind.Warning, 2, 1), (other.Status.Kind, other.Backups.Count, other.SelectedBackup));
        // Opening a file does not apply anything.
        Assert.NotEqual(before, _pad.Ram);
        await other.RestoreCommand.ExecuteAsync();
        Assert.Equal(before, _pad.Ram);

        File.WriteAllText(file, "no");
        await other.ImportCommand.ExecuteAsync();
        Assert.Equal((StatusKind.Error, 2), (other.Status.Kind, other.Backups.Count));
    }
}
