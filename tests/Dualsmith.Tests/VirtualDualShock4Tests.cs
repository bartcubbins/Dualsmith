// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;
using Xunit;

namespace Dualsmith.Tests;

public class VirtualDualShock4Tests
{
    private static readonly PairingInfo Real = new() { DeviceMac = [0xAC, 0x36, 0x1B, 1, 2, 3] };

    [Fact]
    public void AddressIsStable()
    {
        var pad = new VirtualDualShock4(Real, null);

        Assert.Equal("AA:36:1B:01:02:03", pad.Address);
        Assert.Equal([0x12, 3, 2, 1, 0x1B, 0x36, 0xAA], pad.Feature(0x12)![..7]);
        Assert.Equal(0xAC, Real.DeviceMac[0]);
        Assert.NotEqual(new VirtualDualShock4(null, null).Address, new VirtualDualShock4(null, null).Address);
    }

    /// <summary>The kernel driver calculates the angular rate the same way as this app, except for the bias.</summary>
    [Fact]
    public void GyroCalibrationMatchesReal()
    {
        var imu = new ImuCalibration
        {
            GyroPitchBias = 40,
            GyroPitchPlus = 8890,
            GyroPitchMinus = -8810,
            GyroYawPlus = 8700,
            GyroYawMinus = -8720,
            GyroRollPlus = 8900,
            GyroRollMinus = -8800,
            GyroSpeedPlus = 540,
            GyroSpeedMinus = 540,
            AccXPlus = 8200,
            AccXMinus = -8100,
            AccYPlus = 8192,
            AccYMinus = -8192,
            AccZPlus = 8000,
            AccZMinus = -8300
        };
        var answer = new VirtualDualShock4(Real, imu).Feature(0x02)!;
        // The DualSense report, which has the same layout.
        answer[0] = 0x05;
        var seen = ImuCalibration.Parse([.. answer, 0, 0, 0, 0])!;

        Assert.Equal(imu.GyroDps(1040, 200, -300).pitch, seen.GyroDps(1000, 200, -300).pitch, 6);
        Assert.Equal(imu.GyroDps(0, 200, -300).yaw, seen.GyroDps(0, 200, -300).yaw, 6);
        Assert.Equal(imu.AccelG(100, 200, 300), seen.AccelG(100, 200, 300));
    }

    [Fact]
    public void IgnoresDriverColor()
    {
        static byte[] Report(int parts, byte small, byte large, byte blue) =>
            [5, (byte)parts, 0, 0, small, large, 0, 0, blue, 0, 0];

        var pad = new VirtualDualShock4(Real, null, driverHasLight: true);

        Assert.Null(pad.Output(Report(2, 0, 0, 64))!.Lightbar);
        Assert.Equal(new PadFeedback(200, 100, null, null), pad.Output(Report(3, 100, 200, 64)));
        // The motors keep running.
        Assert.Equal(new PadFeedback(200, 100, (0, 0, 9), null), pad.Output(Report(2, 0, 0, 9)));
        // Selected again.
        Assert.Equal(new PadFeedback(0, 0, (0, 0, 64), null), pad.Output(Report(3, 0, 0, 64)));
        Assert.Null(pad.Output([5, 3]));
        Assert.Null(pad.Output(new byte[32]));

        // Windows does not set a colour itself, so the first one comes from a game.
        pad = new VirtualDualShock4(Real, null);
        Assert.Equal(new PadFeedback(0, 0, (0, 0, 64), null), pad.Output(Report(2, 0, 0, 64)));
    }

    [Fact]
    public void HasWiredDescriptors()
    {
        FakeUsbDriver? driver = null;
        var unplugged = 0;
        using var pad = UsbIpPad.PlugIn(EmulationTarget.DualShock4, null, port =>
        {
            driver = new FakeUsbDriver(port);
            return 7;
        }, port => unplugged = port);

        var about = driver!.Import();
        // Full speed, one interface.
        Assert.Equal((2, 1), (about[299], about[311]));
        Assert.Equal([0x05, 0x4C, 0x05, 0xC4, 0x01, 0x00], about[300..306]);

        var all = driver.Get(0x80, 6, 0x0200, 255).Data;
        Assert.Equal((41, 41), (all.Length, all[2] | all[3] << 8));
        Assert.Equal(VirtualDualShock4.ReportDescriptor, driver.Get(0x81, 6, 0x2200, 1000).Data);
        Assert.Equal(37, driver.Get(0xA1, 1, 0x0302, 64).Data.Length);
        Assert.Equal(-32, driver.Get(0xA1, 1, 0x0381, 64).Status);
        Assert.Equal(64, driver.Get(0xA1, 1, 0x0101, 64).Data.Length);

        PadFeedback? feedback = null;
        pad.Feedback += f => feedback = f;
        driver.Submit(false, 3, 32, data: [5, 7, 0, 0, 10, 20, 1, 2, 3, .. new byte[23]]);
        Assert.Equal(0, driver.Reply(false).Status);
        Assert.Equal(new PadFeedback(20, 10, (1, 2, 3), null), feedback);

        var state = new VirtualState { LX = -1 };
        state.Buttons.Add(VirtualButton.A);
        pad.Submit(state, new InputState(), null);
        driver.Submit(true, 4, 64);
        var input = driver.Reply(true).Data;
        Assert.Equal((64, 1, 0, 0x28), (input.Length, input[0], input[1], input[5]));

        pad.Dispose();
        driver.Dispose();
        Assert.Equal(7, unplugged);
    }
}
