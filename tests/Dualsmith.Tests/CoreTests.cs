// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using System.Text;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;
using Xunit;

namespace Dualsmith.Tests;

public class ProtocolTests
{
    [Fact]
    public void CrcMatchesStandardCrc32()
    {
        // The standard check value of CRC-32 for "123456789"; the first byte is passed as the seed.
        Assert.Equal(0xCBF43926u, Crc32.Compute((byte)'1', Encoding.ASCII.GetBytes("23456789")));
    }

    private static byte[] CommonBlock()
    {
        var d = new byte[63];
        d[0] = 10; d[1] = 20; d[2] = 30; d[3] = 40; d[4] = 50; d[5] = 60; d[6] = 7;
        d[7] = 0x20 | 1;                                        // Cross + up-right
        d[8] = 0x01 | 0x80;                                     // L1 + R3
        d[9] = 0x01 | 0x04;                                     // PS + Mute
        d[15] = 0xFE; d[16] = 0xFF;                             // gyro X = -2
        d[32] = 0x05; d[33] = 0x34; d[34] = 0x52; d[35] = 0x10; // x = 0x234, y = 0x105
        d[36] = 0x80;
        d[52] = 0x17;                                           // charging, level 7
        d[53] = 0x08;

        return d;
    }

    private static void AssertCommon(InputState s)
    {
        Assert.Equal((10, 20, 30, 40, 50, 60), (s.LeftX, s.LeftY, s.RightX, s.RightY, s.L2, s.R2));
        Assert.Equal(DPad.NorthEast, s.DPad);
        Assert.Equal(
            Buttons.Cross | Buttons.L1 | Buttons.R3 | Buttons.PS | Buttons.Mute | Buttons.DPadUp | Buttons.DPadRight,
            s.Buttons);
        Assert.Equal(-2, s.GyroX);
        Assert.Equal(new TouchPoint(true, 5, 0x234, 0x105), s.Touch0);
        Assert.False(s.Touch1.Active);
        Assert.Equal(ChargingState.Charging, s.Charging);
        Assert.Equal(75, s.BatteryPercent);
        Assert.True(s.UsbData);
    }

    [Fact]
    public void ParsesUsbReport()
    {
        var r = new byte[64];
        r[0] = 0x01;
        CommonBlock().CopyTo(r, 1);
        AssertCommon(InputParser.Parse(r, false)!);
    }

    [Fact]
    public void ParsesBluetoothReportAndDetectsCorruption()
    {
        var r = new byte[78];
        r[0] = 0x31;
        r[1] = 0xF1;
        CommonBlock().CopyTo(r, 2);
        Crc32.Append(Crc32.SeedInput, r);

        var s = InputParser.Parse(r, true)!;
        Assert.True(s.CrcOk);
        Assert.Equal(15, s.SeqNo);
        Assert.Equal("AC:36:1B:00:00:01", DualSenseDevice.MacFromSerial("ac361b000001"));
        AssertCommon(s);

        r[10] ^= 1;
        Assert.False(InputParser.Parse(r, true)!.CrcOk);
    }

    [Fact]
    public void OutputReportHasSameCommonBlockOnUsbAndBluetooth()
    {
        var o = new OutputState
        {
            RumbleLeft = 200,
            RumbleRight = 100,
            LightR = 1,
            LightG = 2,
            LightB = 3,
            PlayerLeds = 0b10101
        };
        o.RightTrigger.Type = TriggerEffectType.Weapon;
        var usb = OutputReportBuilder.Build(o, false, 0, true, false);
        var bt = OutputReportBuilder.Build(o, true, 5, true, false);
        Assert.Equal((0x02, 48), (usb[0], usb.Length));
        Assert.Equal((0x31, 0x50, 0x10, 78), (bt[0], bt[1], bt[2], bt.Length));
        Assert.Equal(usb[1..48], bt[3..50]);
        Assert.True(Crc32.Verify(Crc32.SeedOutput, bt));
        Assert.Equal((100, 200), (usb[1 + 2], usb[1 + 3]));
        Assert.Equal(0x25, usb[1 + 10]);
        Assert.Equal(new byte[] { 0b10101, 1, 2, 3 }, usb[(1 + 43)..48]);
    }

    /// <summary>Measured on a real controller: without "haptics select" the motors stay off over USB.</summary>
    [Theory]
    [InlineData(true, 200, 0x02, 0x04)]
    [InlineData(false, 200, 0x03, 0)]
    [InlineData(true, 0, 0, 0)]
    public void VibrationReleasesMotors(bool v2, byte power, byte flag0, byte flag2)
    {
        var r = OutputReportBuilder.Build(new OutputState { RumbleLeft = power }, false, 0, v2, false);
        Assert.Equal((flag0, flag2), ((byte)(r[1] & 0x03), (byte)(r[1 + 38] & 0x04)));
    }

    [Fact]
    public void SendsVolumeOnlyWhenChanged()
    {
        var untouched = OutputReportBuilder.Build(new OutputState(), false, 0, true, false);
        Assert.Equal(0, untouched[1] & 0xF0);
        Assert.Equal(new byte[4], untouched[5..9]);

        var one = OutputReportBuilder.Build(new OutputState { HeadphoneVolume = 0 }, false, 0, true, false);
        Assert.Equal(0x10, one[1] & 0xF0);

        var all = OutputReportBuilder.Build(
            new OutputState { HeadphoneVolume = 1, SpeakerVolume = 0.5, MicVolume = 1, AudioPath = AudioPath.Speaker },
            false,
            0,
            true,
            false);
        Assert.Equal(0xF0, all[1] & 0xF0);
        Assert.Equal(new byte[] { 0x7F, 0x50, 0x40, 0x30 }, all[5..9]);
    }

    /// <summary>Measured on a real controller: at volume zero the microphone records silence.</summary>
    [Fact]
    public void MicrophoneIsOnByDefault()
    {
        double? Sent(AudioSettings a)
        {
            var o = new OutputState();
            new AudioLayer(() => a).Apply(null!, o, 0);
            return o.MicVolume;
        }

        Assert.Equal(
            (1, 0.3, 0),
            (Sent(new AudioSettings()), Sent(new AudioSettings
            {
                Microphone = 0.3
            }), Sent(new AudioSettings { Microphone = 0 })));
    }

    [Fact]
    public void DefaultOutputResetsChoice()
    {
        var a = new AudioLayer(() => new AudioSettings());
        Assert.Null(a.Path(AudioOutput.Default));
        Assert.Equal(AudioPath.Speaker, a.Path(AudioOutput.Speaker));
        Assert.Equal(AudioPath.Headphones, a.Path(AudioOutput.Default));
    }

    [Fact]
    public void GentleTiltReturns()
    {
        static float Degrees(Quaternion q) => 2 * MathF.Acos(Math.Min(1, MathF.Abs(q.W))) * 180 / MathF.PI;
        Quaternion Turned(float degrees) => Quaternion.CreateFromAxisAngle(Vector3.UnitZ, degrees * MathF.PI / 180);

        var tilt = new GentleTilt();
        // The initial orientation does not matter.
        Assert.InRange(Degrees(tilt.Step(Turned(70), 0.016f)), 0, 0.1f);
        var max = 0f;

        for (var i = 0; i < 60; i++)
        {
            max = Math.Max(max, Degrees(tilt.Step(Turned(160), 0.016f)));
        }

        Assert.InRange(max, 6, GentleTilt.MaxDegrees + 0.1f);
        for (var i = 0; i < 2000; i++)
        {
            tilt.Step(Turned(160), 0.016f);
        }

        Assert.InRange(Degrees(tilt.Step(Turned(160), 0.016f)), 0, 0.5f);
        var right = new GentleTilt();
        right.Step(Turned(0), 0.016f);

        for (var i = 0; i < 30; i++)
        {
            right.Step(Turned(10), 0.016f);
        }

        // Same direction as the controller.
        Assert.True(right.Step(Turned(10), 0.016f).Z > 0);
    }

    [Fact]
    public void MotionTrackerIgnoresDrift()
    {
        var m = new MotionTracker();
        var up = System.Numerics.Vector3.UnitY;
        var error = new System.Numerics.Vector3(0.8f, -0.5f, 0.3f);

        for (var i = 0; i < 3000; i++)
        {
            m.Feed(error, up, 0.004f);
        }

        m.Recenter();
        // One second at 60 °/s around x (pitch), gravity turns the other way in sensor axes.
        for (var i = 1; i <= 250; i++)
        {
            var a = i * 0.004f * MathF.PI / 3;
            m.Feed(
                error + new System.Numerics.Vector3(60, 0, 0),
                new System.Numerics.Vector3(0, MathF.Cos(a), -MathF.Sin(a)),
                0.004f);
        }

        var q = m.Relative;
        Assert.InRange(2 * MathF.Asin(q.X) * 180 / MathF.PI, 59, 61);
        Assert.InRange(q.Y, -0.02f, 0.02f);
        Assert.InRange(q.Z, -0.02f, 0.02f);
    }

    [Fact]
    public void GyroIsScaledToDegreesPerSecond()
    {
        var b = new byte[41];
        b[0] = 0x05;

        void W(int o, short v) => BitConverter.GetBytes(v).CopyTo(b, o);

        foreach (var o in new[] { 7, 11, 15 }) { W(o, 8856); W(o + 2, -8856); }
        W(19, 540); W(21, 540);
        foreach (var o in new[] { 23, 27, 31 }) { W(o, 8192); W(o + 2, -8192); }
        var c = ImuCalibration.Parse(b)!;

        Assert.Equal(540, c.GyroDps(8856, 0, 0).pitch, 3);
        Assert.Equal(1, c.AccelG(8192, 0, 0).x, 3);
    }
}

public class StickTests
{
    [Fact]
    public void WizardCorrectsOffCenterAndUnevenStick()
    {
        // Simulated worn stick: centre at (140, 118), elliptic and smaller than the full range.
        static (byte, byte) Stick(double a, double r) =>
            ((byte)Math.Round(140 + Math.Cos(a) * 95 * r), (byte)Math.Round(118 + Math.Sin(a) * 110 * r));

        var cal = new StickCalibrator();
        cal.StartCenter();

        for (var i = 0; i < 100; i++)
        {
            cal.Feed(140, 118);
        }

        cal.StartRange();
        for (var i = 0; i < 3600; i++) { var (x, y) = Stick(i * Math.PI / 600, 1); cal.Feed(x, y); }
        Assert.Equal(1, cal.RangeCoverage, 1);
        var data = cal.Finish();

        foreach (var algorithm in new[]
        {
            CalibrationAlgorithm.LinearAxis,
            CalibrationAlgorithm.Radial,
            CalibrationAlgorithm.Hybrid
        })
        {
            var s = new StickSettings { Algorithm = algorithm, Calibration = data, DeadzoneType = DeadzoneType.None };
            Assert.Equal((0, 0), StickProcessor.Process(140, 118, s));
            var meter = new CircularityMeter();

            for (var i = 0; i < 720; i++)
            {
                var (rx, ry) = Stick(i * Math.PI / 360, 1);
                var (x, y) = StickProcessor.Process(rx, ry, s);
                meter.Feed(x, y);
            }

            Assert.True(meter.AverageErrorPercent < 2, $"{algorithm}: {meter.AverageErrorPercent:F2}%");
        }
    }

    /// <summary>In the app, reports arrive on the input thread while buttons are clicked on the UI thread.</summary>
    [Fact]
    public void WizardAdvancesDuringInput()
    {
        var cal = new StickCalibrator();
        using var stop = new CancellationTokenSource();
        var input = new Thread(() =>
        {
            for (var i = 0; !stop.IsCancellationRequested; i++)
            {
                cal.Feed((byte)(i % 256), (byte)(i / 7 % 256));
            }
        });
        input.Start();

        try
        {
            for (var i = 0; i < 200; i++)
            {
                cal.StartCenter();
                SpinWait.SpinUntil(() => cal.CenterSamples > 100);
                cal.StartRange();
                SpinWait.SpinUntil(() => cal.RangeSamples > 100);
                Assert.InRange(cal.RangeCoverage, 0, 1);
                Assert.True(cal.Finish().IsCalibrated);

                if (i % 10 == 0)
                {
                    cal.Cancel();
                }
            }
        }
        finally
        {
            stop.Cancel();
            input.Join();
        }
    }

    [Fact]
    public void AntiDeadzoneSurvivesResponseCurve()
    {
        var s = new StickSettings
        {
            DeadzoneType = DeadzoneType.None,
            AntiDeadzone = 0.25,
            Curve = ResponseCurve.Exponential,
            CurveStrength = 3
        };
        Assert.True(StickProcessor.PostProcess(0.05, 0, s).x >= 0.25);
        Assert.Equal((0, 0), StickProcessor.PostProcess(0, 0, s));
    }

    [Theory]
    [InlineData(1, 0, 1, 0)]
    [InlineData(0.70710678, 0.70710678, 1, 1)]
    public void CircleToSquareReachesCorners(double u, double v, double x, double y)
    {
        var r = StickProcessor.CircleToSquare(u, v);
        Assert.Equal(x, r.x, 3);
        Assert.Equal(y, r.y, 3);
    }
}

public class HardwareCalibrationTests
{
    private static HardwareCalibration Create(FakeController f) => new(f, false, new object(), _ => { });

    [Fact]
    public void CenterAndRangeUseDocumentedCommands()
    {
        var f = new FakeController();
        var c = Create(f);
        c.CenterBegin(); c.CenterSample(); c.CenterEnd(); c.RangeBegin(); c.RangeEnd();
        Assert.Equal(["82:1,1,1", "82:3,1,1", "82:2,1,1", "82:1,1,2", "82:2,1,2"], f.Log);
        // Nothing saved yet.
        Assert.Empty(f.Flash);
    }

    [Fact]
    public void SaveCommitsRamAndLeavesMemoryLocked()
    {
        var f = new FakeController();
        var c = Create(f);
        var values = Enumerable.Range(1, 12).Select(i => (ushort)(i * 1000)).ToArray();
        c.WriteFineTune(values);
        Assert.Empty(f.Flash);
        c.SavePermanently();
        Assert.Equal(values, f.Flash);
        Assert.Equal(NvsState.Locked, c.GetNvsState());
    }

    [Fact]
    public void ReportsRejectedWritesAndFailedUnlock()
    {
        Assert.Throws<CalibrationException>(() =>
            Create(new FakeController { RejectWrites = true }).WriteFineTune(new ushort[12]));
        var f = new FakeController { FailUnlock = true };
        Assert.Throws<CalibrationException>(() => Create(f).SavePermanently());
        Assert.Empty(f.Flash);
    }

    [Theory]
    [InlineData("Jan 29 2034", false)]
    [InlineData("Mar 10 2021", false)]
    [InlineData("Jun 14 2024", true)]
    public void BlocksClonesAndOldFirmware(string date, bool allowed) =>
        Assert.Equal(
            allowed, Create(new FakeController()).GetBlockReason(false, new FirmwareInfo { BuildDate = date }) == null);

    [Fact]
    public void BlocksBluetooth() =>
        Assert.NotNull(Create(new FakeController()).GetBlockReason(true, new FirmwareInfo { BuildDate = "Jun 14 2024" }));
}

public class EmulationTests
{
    [Fact]
    public void DefaultProfileMapsButtonsAndSticks()
    {
        var v = new InputMapper().Map(
            new InputState
            {
                LeftX = 255,
                LeftY = 128,
                RightX = 128,
                RightY = 128,
                R2 = 255,
                Buttons = Buttons.Cross | Buttons.DPadLeft
            },
            new DeviceProfile(),
            null);
        Assert.Equal(
            [VirtualButton.A, VirtualButton.DPadLeft], Enum.GetValues<VirtualButton>().Where(v.Buttons.Contains));
        Assert.Equal(1, v.LX, 2);
        Assert.Equal(0, v.RX);
        Assert.Equal((0d, 1d), (v.LT, v.RT));
    }

    [Fact]
    public void Ds4ReportLayout()
    {
        var v = new VirtualState { RT = 1 };
        v.Buttons.Add(VirtualButton.A);
        v.Buttons.Add(VirtualButton.TouchpadClick);
        var r = Ds4Report.Build(v, new InputState { Touch0 = new TouchPoint(true, 3, 1919, 1079) }, null, 1);
        Assert.Equal(63, r.Length);
        Assert.Equal((128, 128), (r[0], r[1]));
        // Cross + no D-pad.
        Assert.Equal(0x28, r[4]);
        // R2
        Assert.Equal(0x08, r[5]);
        // Touchpad click + counter 1.
        Assert.Equal(0b110, r[6]);
        Assert.Equal(255, r[8]);
        Assert.Equal(3, r[34]);
        Assert.Equal(1919, r[35] | (r[36] & 0xF) << 8);
        Assert.InRange(r[36] >> 4 | r[37] << 4, 930, 942);
        Assert.Equal(0x80, r[38]);

        v.Touches = false;
        r = Ds4Report.Build(v, new InputState { Touch0 = new TouchPoint(true, 3, 1919, 1079) }, null, 1);
        Assert.Equal(0x80, r[34]);
    }

    [Theory]
    [InlineData(EmulationTarget.DualShock4, true, TouchpadMode.None, true, true)]
    [InlineData(EmulationTarget.DualShock4, false, TouchpadMode.None, false, false)]
    [InlineData(EmulationTarget.DualShock4, false, TouchpadMode.RightStick, true, false)]
    [InlineData(EmulationTarget.DualShock4, true, TouchpadMode.Mouse, false, true)]
    [InlineData(EmulationTarget.Xbox360, true, TouchpadMode.None, false, true)]
    public void TouchpadTarget(
        EmulationTarget target, bool toGame, TouchpadMode mode, bool taken, bool touches)
    {
        var p = new DeviceProfile();
        p.Emulation.Target = target;
        p.Emulation.TouchpadToGame = toGame;
        p.Emulation.Touchpad = mode;
        Assert.Equal(taken, p.Emulation.TouchpadIsTaken);
        Assert.Equal(touches, new InputMapper().Map(new InputState(), p, null).Touches);
    }
}

public class SettingsTests
{
    [Fact]
    public void ProfileSurvivesJson()
    {
        var p = new DeviceProfile();
        p.LeftStick.Calibration.CenterX = 133;
        p.Emulation.Mappings[0].Turbo = true;
        var back =
            System.Text.Json.JsonSerializer.Deserialize<DeviceProfile>(System.Text.Json.JsonSerializer.Serialize(p))!;
        Assert.Equal(133, back.LeftStick.Calibration.CenterX);
        Assert.True(back.Emulation.Mappings[0].Turbo);
        Assert.Equal(p.Emulation.Mappings.Count, back.Emulation.Mappings.Count);
    }

    [Fact]
    public void PrefersCableOverBluetooth()
    {
        (string Key, bool Bt)[] all = [("A", true), ("A", false), ("B", true)];
        Assert.Equal(
            [("A", false), ("B", true)], Dualsmith.Core.DeviceManager.PickActive(all, d => d.Key, d => d.Bt));
    }

    [Fact]
    public void SelectsFavoriteOnConnect()
    {
        string? Select(string[] all, string[] added, string? now, string? favorite) =>
            Dualsmith.Core.DeviceManager.Select(all, added, now, favorite, d => d[..1]);

        // The first controller is selected until the preferred one connects.
        Assert.Equal("A usb", Select(["A usb"], ["A usb"], null, "B"));
        // Even if it connects last.
        Assert.Equal("B bt", Select(["A usb", "B bt"], ["B bt"], "A usb", "B"));
        // Other controllers do not change the selection.
        Assert.Equal("A usb", Select(["A usb", "C bt"], ["C bt"], "A usb", "B"));
        // No preferred controller.
        Assert.Equal("A usb", Select(["A usb", "B bt"], ["B bt"], "A usb", null));
        // Only when it connects.
        Assert.Equal("A usb", Select(["A usb", "B bt"], [], "A usb", "B"));
    }

    [Fact]
    public void KeepsSelectionUntilDisconnect()
    {
        string? Select(string[] all, string[] added, string? now) =>
            Dualsmith.Core.DeviceManager.Select(all, added, now, "B", d => d[..1]);

        // From Bluetooth to the cable.
        Assert.Equal("A usb", Select(["C bt", "A usb"], ["A usb"], "A bt"));
        Assert.Equal("C bt", Select(["C bt", "D bt"], [], "B bt"));
        Assert.Null(Select([], [], "B bt"));
    }

    [Fact]
    public void OffersSpareBluetoothOnlyWithCable()
    {
        string[] all = ["A usb", "A bt", "B bt", "C usb"];

        string? Spare(string? used) =>
            Dualsmith.Core.DeviceManager.FindSpare(all, used, d => d[..1], d => d.EndsWith("bt"));

        Assert.Equal(("A bt", null, null, null), (Spare("A usb"), Spare("B bt"), Spare("C usb"), Spare(null)));
    }

    [Fact]
    public void BackupsAreDeduplicated()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        try
        {
            var b = new CalibrationBackups(dir);
            b.Add("AA:BB", [1, 2]);
            b.Add("AA:BB", [1, 2]);
            b.Add("AA:BB", [3, 4]);
            Assert.Equal(2, b.Load("AA:BB").Count);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void EdgeIsSavedOnOneLine()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        try
        {
            var measured = new SoftwareCalibration();
            measured.LeftStick.Calibration.RadialCentered[3] = 0.9123456789012345;
            var backup = new CalibrationBackup { CreatedAt = DateTime.Now, Software = measured };
            new CalibrationBackups(dir).Add("AA:BB", backup);

            var file = Path.Combine(dir, "AA-BB.json");
            Assert.Contains("\"RadialCentered\": [1,1,1,0.9123456789012345,1", File.ReadAllText(file));
            // One value per line, as in files of other programs.
            File.WriteAllText(file, File.ReadAllText(file).Replace(",1", ",\n        1.0"));

            var kept = Assert.Single(new CalibrationBackups(dir).Load("AA:BB", software: true)).Software!;
            Assert.Equal(
                measured.LeftStick.Calibration.RadialCentered, kept.LeftStick.Calibration.RadialCentered);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(15, 1)]
    [InlineData(55, 0b111)]
    [InlineData(100, 0b11111)]
    public void BatteryLeds(int percent, byte leds) => Assert.Equal(leds, LightEffects.LevelLeds(percent));
}
