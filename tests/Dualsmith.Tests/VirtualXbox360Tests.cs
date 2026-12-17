// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Net.Sockets;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;
using Xunit;

namespace Dualsmith.Tests;

public class VirtualXbox360Tests
{
    [Fact]
    public void ReportLayout()
    {
        var state = new VirtualState { LX = 1, LY = -1, RX = -1, RY = 0.5, LT = 1, RT = 0.5 };
        Assert.Equal([0, 20, .. new byte[18]], VirtualXbox360.InputReport(new VirtualState()));

        foreach (var button in new[] { VirtualButton.X, VirtualButton.DPadUp, VirtualButton.Guide })
        {
            state.Buttons.Add(button);
        }

        var r = VirtualXbox360.InputReport(state);
        short At(int i) => BinaryPrimitives.ReadInt16LittleEndian(r.AsSpan(i));

        Assert.Equal([0, 20, 0x01, 0x44, 255, 128], r[..6]);
        // The Y axis points up.
        Assert.Equal((32767, 32767, -32767, -16384), (At(6), At(8), At(10), At(12)));
        Assert.Equal(new byte[6], r[14..]);
    }

    [Fact]
    public void TouchpadIsBackButton()
    {
        var state = new VirtualState();
        state.Buttons.Add(VirtualButton.TouchpadClick);
        Assert.Equal(0x20, VirtualXbox360.InputReport(state)[2]);

        state.Buttons.Add(VirtualButton.Back);
        Assert.Equal(0x20, VirtualXbox360.InputReport(state)[2]);
    }

    [Fact]
    public void ParsesVibrationAndPlayerNumber()
    {
        var pad = new VirtualXbox360();

        Assert.Equal(new PadFeedback(200, 100, null, null), pad.Output([0, 8, 0, 200, 100, 0, 0, 0]));
        Assert.Equal(new PadFeedback(200, 100, null, 0), pad.Output([1, 3, 2]));
        Assert.Equal(new PadFeedback(200, 100, null, 3), pad.Output([1, 3, 9]));
        Assert.Equal(new PadFeedback(0, 0, null, 3), pad.Output([0, 8, 0, 0, 0, 0, 0, 0]));
        // All LEDs off.
        Assert.Null(pad.Output([1, 3, 0]));
        Assert.Null(pad.Output([2, 8, 3]));
        Assert.Null(pad.Output([]));
    }

    [Fact]
    public void DescribesAllInterfaces()
    {
        FakeUsbDriver? driver = null;
        using var pad = UsbIpPad.PlugIn(
            EmulationTarget.Xbox360, null, port => { driver = new FakeUsbDriver(port); return 1; }, _ => { });
        var about = driver!.Import();
        // Full speed, four interfaces.
        Assert.Equal((2, 4), (about[299], about[311]));
        Assert.Equal([0x04, 0x5E, 0x02, 0x8E, 0x01, 0x14], about[300..306]);

        var all = driver.Get(0x80, 6, 0x0200, 255).Data;
        Assert.Equal((153, 153), (all.Length, all[2] | all[3] << 8));
        Assert.Equal(4, driver.Get(0xC0, 1, 0, 4).Data.Length);
        Assert.Equal(-32, driver.Get(0xC1, 1, 0x0100, 20).Status);

        // Stays unanswered, because an error would make the driver retry.
        var headset = driver.Submit(true, 2, 32);
        var buttons = driver.Submit(true, 1, 32);
        pad.Submit(new VirtualState { LT = 1 }, new InputState(), null);
        var reply = driver.Reply(true);
        Assert.Equal((buttons, 20, 255), (reply.Number, reply.Data.Length, reply.Data[4]));

        driver.Unlink(headset);
        Assert.Equal((4, -104), (driver.Reply(false) is var gone ? gone.Command : 0, gone.Status));
        driver.Submit(true, 5, 32);
        Assert.Equal(-32, driver.Reply(false).Status);
        driver.Dispose();
    }

    [Fact]
    public void CleansUpAfterRefusal()
    {
        var taken = 0;
        Assert.Throws<IOException>(() => UsbIpPad.PlugIn(EmulationTarget.Xbox360, null, port =>
        {
            taken = port;
            throw new IOException();
        }, _ => Assert.Fail("It was never plugged in")));
        Assert.ThrowsAny<SocketException>(() => new FakeUsbDriver(taken));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => UsbIpPad.PlugIn(EmulationTarget.DualSense, null, _ => 1, _ => { }));
    }
}
