// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Hid;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public class CenterByHandTests
{
    private const double One = CenterCalibrationViewModel.Step;

    private static readonly InputState Resting = new() { LeftX = 140, LeftY = 118, RightX = 120, RightY = 130 };

    private static (SoftwareCalibrationViewModel Vm, CenterCalibrationViewModel Center) Create(DeviceProfile p)
    {
        var vm = new SoftwareCalibrationViewModel(p, () => Resting, () => { }, () => { });
        vm.Centers.Start();
        return (vm, vm.Centers);
    }

    [Fact]
    public void DpadMovesDot()
    {
        var (_, c) = Create(new DeviceProfile());
        var before = c.GetTilt(0, Resting);
        c.SetHeld(Buttons.None, 0);
        c.SetHeld(Buttons.DPadLeft, 0.1);
        // Still the same press.
        c.SetHeld(Buttons.DPadLeft, 0.2);

        var after = c.GetTilt(0, Resting);
        Assert.Equal(before.X - One / 127.5, after.X, 9);
        Assert.Equal(before.Y, after.Y, 9);
        c.SetHeld(Buttons.None, 0.3);
        c.SetHeld(Buttons.DPadDown, 0.4);
        Assert.Equal(before.Y + One / 127.5, c.GetTilt(0, Resting).Y, 9);
    }

    [Fact]
    public void HeldDirectionRepeats()
    {
        var (_, c) = Create(new DeviceProfile());
        for (var t = 0.0; t < 0.3; t += 0.015)
        {
            c.SetHeld(Buttons.DPadRight, t);
        }

        Assert.Equal((127.5, 127.5), c.GetCenter(0));
        c.SetHeld(Buttons.None, 1);

        for (var t = 2.0; t < 3; t += 0.015)
        {
            c.SetHeld(Buttons.DPadRight, t);
        }

        Assert.InRange((127.5 - c.GetCenter(0).X) / One, 9, 13);
        for (var t = 10.0; t < 30; t += 0.05)
        {
            c.SetHeld(Buttons.DPadRight, t);
        }

        Assert.Equal(127.5 * (1 - CenterCalibrationViewModel.Limit), c.GetCenter(0).X, 6);
    }

    [Fact]
    public void HeldDirectionAccelerates()
    {
        var (_, c) = Create(new DeviceProfile());
        c.SetHeld(Buttons.None, 0);

        double Went(double from, double to)
        {
            var before = c.GetCenter(0).X;
            for (var t = from; t < to; t += 0.01)
            {
                c.SetHeld(Buttons.DPadRight, t);
            }

            return (before - c.GetCenter(0).X) / One;
        }

        Assert.InRange(Went(1, 2), 9, 14);
        Assert.InRange(Went(2.5, 3.5), 70, 105);
    }

    [Fact]
    public void L1AndR1SelectStick()
    {
        var (_, c) = Create(new DeviceProfile());
        c.SetHeld(Buttons.None, 0);
        c.SetHeld(Buttons.R1, 0.1);
        c.SetHeld(Buttons.R1 | Buttons.DPadUp, 0.2);
        Assert.Equal((1, (127.5, 127.5), (127.5, 127.5 + One)), (c.Chosen, c.GetCenter(0), c.GetCenter(1)));
        c.SetHeld(Buttons.None, 0.3);
        c.SetHeld(Buttons.L1, 0.4);
        Assert.Equal(0, c.Chosen);
    }

    [Fact]
    public void ChangesNothingBeforeConfirm()
    {
        var p = new DeviceProfile();
        var (vm, c) = Create(p);
        c.Move(0, -5, 0);
        c.Cancel();
        c.Finish();
        Assert.Equal(
            (127.5, CalibrationAlgorithm.None, false),
            (p.LeftStick.Calibration.CenterX, p.LeftStick.Algorithm, vm.IsCalibrated));
    }

    [Fact]
    public void CenterWorksAlone()
    {
        var p = new DeviceProfile();
        var (vm, c) = Create(p);
        for (var i = 0; i < 500; i++)
        {
            vm.Feed(Resting);
        }

        c.UseRestPosition();
        Assert.Equal((140d, 118d), (Math.Round(c.GetCenter(0).X, 6), Math.Round(c.GetCenter(0).Y, 6)));
        c.Finish();
        Assert.Equal((CalibrationAlgorithm.CenterOffset, true), (p.LeftStick.Algorithm, vm.IsCalibrated));
        var (x, y) = StickProcessor.Calibrate(120, 130, p.RightStick);
        Assert.Equal((0d, 0d), (Math.Round(x, 6), Math.Round(y, 6)));
        Assert.False(p.LeftStick.Calibration.HasEdge);

        // Continues from the current state.
        c.Start();
        Assert.Equal(140, c.GetCenter(0).X, 6);
    }

    [Fact]
    public void CenterKeepsMeasuredEdge()
    {
        var measured = new StickCalibrator();
        measured.StartCenter();

        for (var i = 0; i < 300; i++)
        {
            measured.Feed(128, 128);
        }

        measured.StartRange();
        for (var i = 0; i < 3600; i++)
        {
            measured.Feed(
                (byte)Math.Round(128 + 110 * Math.Cos(i * Math.PI / 1800)),
                (byte)Math.Round(128 + 110 * Math.Sin(i * Math.PI / 1800)));
        }

        var data = measured.Finish().WithCenter(134, 128);
        foreach (var algorithm in new[] { CalibrationAlgorithm.Radial, CalibrationAlgorithm.Hybrid })
        {
            var s = new StickSettings { Algorithm = algorithm, Calibration = data };
            Assert.Equal((0d, 0d), StickProcessor.Calibrate(134, 128, s));

            foreach (var (x, y) in new (byte, byte)[] { (238, 128), (18, 128), (128, 238), (128, 18) })
            {
                var p = StickProcessor.Calibrate(x, y, s);
                Assert.InRange(Math.Sqrt(p.x * p.x + p.y * p.y), 0.97, 1.03);
            }
        }
    }
}

public class StepsByThemselvesTests
{
    [Fact]
    public void AdvancesAfterHold()
    {
        var auto = new AutoStep();
        Assert.False(auto.Step(0, true));
        // Finished, but the step has not been read yet.
        Assert.False(auto.Step(1, true));
        Assert.False(auto.Step(1.4, false));
        Assert.False(auto.Step(1.6, true));
        Assert.False(auto.Step(2, true));
        Assert.True(auto.Step(2.3, true));
        // The next step.
        Assert.False(auto.Step(2.4, true));
    }

    [Fact]
    public void DetectsWrongCorner()
    {
        var watch = new CornerWatch();
        watch.Begin(-1, -1);
        watch.Feed(0, 0);
        Assert.False(watch.IsWrongWay);
        watch.Feed(0.7, 0.7);
        Assert.True(watch.IsWrongWay);
        watch.Feed(-0.7, -0.7);
        Assert.Equal((CornerStage.LetGo, false), (watch.Stage, watch.IsWrongWay));
    }

    /// <summary>A corner counts from half of the travel, as shown in the picture.</summary>
    [Theory]
    [InlineData(-0.38, -0.38, CornerStage.LetGo)]
    [InlineData(-0.33, -0.33, CornerStage.Push)]
    [InlineData(-0.9, -0.1, CornerStage.LetGo)]
    [InlineData(-0.9, 0.1, CornerStage.Push)]
    public void CornerIsQuarter(double x, double y, CornerStage stage)
    {
        var watch = new CornerWatch();
        watch.Begin(-1, -1);
        watch.Feed(0, 0);
        Assert.Equal(new StickGoal((-1, -1), (0, 0), 0.5), watch.Goal);

        watch.Feed(x, y);
        Assert.Equal(stage, watch.Stage);
        Assert.Equal(stage == CornerStage.Push ? (-1, -1) : null, watch.Goal?.Side);
    }

    [Fact]
    public void IgnoresStickHeldAtStart()
    {
        var watch = new CornerWatch();

        void Hold(double x, double y, int reports = 100) { for (var i = 0; i < reports; i++) watch.Feed(x, y); }

        watch.Begin(-1, -1);
        Hold(0.7, -0.7);
        Hold(0.05, 0.02);
        Assert.Equal((CornerStage.Push, false), (watch.Stage, watch.IsWrongWay));
        Hold(-0.7, -0.7, 10);
        Hold(0.05, 0.02);
        Assert.Equal(CornerStage.Done, watch.Stage);

        // Already in the corner when it is requested.
        watch.Begin(1, -1, false);
        Hold(0.7, -0.7, 10);
        Assert.Equal(CornerStage.LetGo, watch.Stage);
        Hold(0.05, 0.02);
        Assert.Equal(CornerStage.Done, watch.Stage);
    }

    [Fact]
    public void WaitsForStickRelease()
    {
        var vm = new SoftwareCalibrationViewModel(new DeviceProfile(), () => new InputState(), () => { }, () => { });

        void Hold(byte x, int reports) { for (var i = 0; i < reports; i++)
            vm.Feed(new InputState { LeftX = x, LeftY = 128, RightX = 128, RightY = 128 }); }

        Hold(128, 10);
        // Nothing measured.
        Assert.False(vm.AdvancesAutomatically);
        vm.StepCommand.Execute(null);
        Hold(128, SoftwareCalibrationViewModel.EnoughSamples + 1);
        Assert.True(vm.AdvancesAutomatically);
        Hold(250, 1);
        Assert.False(vm.AdvancesAutomatically);
    }

    [Fact]
    public void PsCombinationsAreShortcuts()
    {
        var presses = new PressBuffer();
        presses.Feed(new InputState());
        presses.Feed(new InputState { Buttons = Buttons.PS });
        presses.Feed(new InputState { Buttons = Buttons.PS | Buttons.Cross });
        Assert.Equal(Buttons.None, presses.Drain());

        List<int> keys = [];
        var pad = new PadNavigator((k, _) => keys.Add(k));

        PadStep Feed(
            Buttons b,
            double time) =>
                pad.Feed(
                    new InputState { Buttons = b, LeftX = 128, LeftY = 128, RightX = 128, RightY = 128 },
                    time,
                    false,
                    true);

        Feed(Buttons.None, 0);
        Feed(Buttons.PS, 0.1);
        Assert.Equal(PadStep.None, Feed(Buttons.PS | Buttons.R1 | Buttons.DPadUp, 0.2));
        // PS was released first.
        Feed(Buttons.DPadUp, 0.3);
        Assert.Empty(keys);
    }
}

public class SoftwareCalibrationStatusTests
{
    [Fact]
    public void RequiresEmulation()
    {
        var e = new EmulationSettings();
        Assert.False(SoftwareCalibrationStatus.From(e, EmulationTarget.None).Works);

        foreach (var target in new[] { EmulationTarget.Xbox360, EmulationTarget.DualShock4, EmulationTarget.DualSense })
        {
            Assert.True(SoftwareCalibrationStatus.From(e, target).Works);
        }

        e.ApplyStickProcessing = false;
        // The triggers.
        Assert.True(SoftwareCalibrationStatus.From(e, EmulationTarget.Xbox360).Works);
        e.ApplyTriggerProcessing = false;
        Assert.False(SoftwareCalibrationStatus.From(e, EmulationTarget.Xbox360).Works);
        Assert.NotEqual(
            SoftwareCalibrationStatus.From(e, EmulationTarget.None).Title,
            SoftwareCalibrationStatus.From(e, EmulationTarget.None, true).Title);
    }
}

public class DemoPadTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void DemoReportsAreValid(int number, bool bluetooth)
    {
        using var pad = new DemoPad(number, bluetooth);
        var buffer = new byte[pad.InputReportLength];

        for (var i = 0; i < 20; i++)
        {
            Assert.Equal(buffer.Length, pad.Read(buffer));
            var s = InputParser.Parse(buffer, bluetooth);
            Assert.NotNull(s);
            Assert.True(s.IsFullReport);
        }

        if (bluetooth)
        {
            Assert.Equal(
                Crc32.Compute(Crc32.SeedInput, buffer.AsSpan(0, buffer.Length - 4)),
                BitConverter.ToUInt32(buffer, buffer.Length - 4));
        }

        Assert.True(DemoPad.IsKey("02:DE:50:00:00:01") && !DemoPad.IsKey("AA:BB:CC:00:00:01"));
    }

    [Fact]
    public void DemoFollowsSettings()
    {
        var how = new DemoPadSettings { Color = "Z1", Battery = 15, IsCharging = false, Moves = false, Drift = 0 };
        using var pad = new DemoPad(3, how);
        var buffer = new byte[pad.InputReportLength];

        InputState Next()
        {
            pad.Read(buffer);
            return InputParser.Parse(buffer, how.IsBluetooth)!;
        }

        var s = Next();
        Assert.Equal((15, ChargingState.Discharging), ((int)s.BatteryPercent, s.Charging));
        Assert.InRange(s.LeftX, 126, 129);

        // Applied immediately, without reconnecting.
        (how.Battery, how.IsCharging, how.Drift) = (95, true, 0.2);
        s = Next();
        Assert.Equal((95, ChargingState.Charging), ((int)s.BatteryPercent, s.Charging));
        Assert.InRange(s.LeftX, 151, 155);

        Assert.True(pad.Fits(how));
        Assert.False(pad.Fits(how.Copy()));
        how.Color = "00";
        Assert.False(pad.Fits(how));
    }

    [Fact]
    public void DemoDoesNotPressUserButtons()
    {
        var seen = Buttons.None;
        for (var t = 0.0; t < DemoScript.Seconds; t += 0.01)
        {
            var now = DemoScript.At(t);
            seen |= now.Buttons;
            Assert.True(Math.Abs(now.LeftX) <= 1.01 && Math.Abs(now.RightY) <= 1.01 && now.L2 is >= 0 and <= 1);
        }

        Assert.Equal(Buttons.None, seen & (Buttons.Cross | Buttons.Circle | Buttons.PS | Buttons.Mute));
        Assert.True((seen & Buttons.R3) != 0);
    }

    [Fact]
    public void DemoCompletesStickCalibration()
    {
        var vm = new SoftwareCalibrationViewModel(new DeviceProfile(), () => new InputState(), () => { }, () => { });
        vm.StepCommand.Execute(null);

        for (var t = 0.0; t < DemoScript.Seconds * 2 && vm.IsMeasuring; t += 0.004)
        {
            var now = DemoScript.At(t);
            vm.Feed(new InputState
            {
                LeftX = Axis(now.LeftX),
                LeftY = Axis(now.LeftY),
                RightX = Axis(now.RightX),
                RightY = Axis(now.RightY)
            });

            if (vm.AdvancesAutomatically)
            {
                vm.StepCommand.Execute(null);
            }
        }

        Assert.True(vm.IsCalibrated);

        static byte Axis(double v) => (byte)Math.Clamp(Math.Round(127.5 + v * 127.5), 0, 255);
    }
}
