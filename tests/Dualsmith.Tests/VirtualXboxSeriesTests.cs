// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;
using Xunit;

namespace Dualsmith.Tests;

public class VirtualXboxSeriesTests
{
    /// <summary>The compiled example of a gamepad in 2.2.2 of [MS-GIPUSB].</summary>
    private const string Example =
        "1000010000000000000000000000B600" + "770016001B001C002300290046000000" + "00000000000001010000000006010203"
        + "04060705010405060A011A0057696E64" + "6F77732E58626F782E496E7075742E47" + "616D657061640356FF7697FD9B8145AD"
        + "45B645BBA526D62C402E08DF07E145A5" + "ABA3127AF197B5E71FF3B88673E940A9" + "F82F21263ACFB7021700200E00010010"
        + "00000000000000000000000000000017" + "00090900010008000000000000000000" + "000000000000";

    [Fact]
    public void MetadataMatchesSpecification() =>
        Assert.Equal(Example, Convert.ToHexString(GipMetadata.Build(1, 0, GipMetadata.Standard, 14)));

    [Fact]
    public void ReportLayout()
    {
        var state = new VirtualState { LX = 1, LY = -1, RX = -1, RY = 0.5, LT = 1, RT = 0.5 };
        Assert.Equal([0x20, 0, 0, 32, .. new byte[32]], VirtualXboxSeries.InputReport(new VirtualState()));

        foreach (var button in new[] { VirtualButton.X, VirtualButton.DPadUp, VirtualButton.TouchpadClick })
        {
            state.Buttons.Add(button);
        }

        var r = VirtualXboxSeries.InputReport(state);
        short At(int i) => BinaryPrimitives.ReadInt16LittleEndian(r.AsSpan(i));

        Assert.Equal((0x0140, 1023, 512), (At(4), At(6), At(8)));
        // The Y axis points up.
        Assert.Equal((32767, 32767, -32767, -16384), (At(10), At(12), At(14), At(16)));
        // Share.
        Assert.Equal([1, .. new byte[17]], r[18..]);
    }

    [Fact]
    public void ParsesMotors()
    {
        using var pad = new VirtualXboxSeries();

        Assert.Equal(
            new PadFeedback(155, 76, null, null, null, 255, 51), pad.Output([0, 0x0F, 100, 20, 61, 30, 255, 0, 0]));
        Assert.Equal(
            new PadFeedback(155, 76, null, null, null, 25, 51), pad.Output([0, 0x08, 10, 0, 0, 0, 255, 0, 0]));
        Assert.Null(pad.Output([]));
    }

    /// <summary>The conversation with the Windows driver, from plugging in to vibration.</summary>
    [Fact]
    public void ConnectsLikeRealController()
    {
        FakeUsbDriver? driver = null;
        using var pad = UsbIpPad.PlugIn(
            EmulationTarget.XboxSeries, null, port => { driver = new FakeUsbDriver(port); return 1; }, _ => { });
        using var host = driver!;
        var feedback = new List<PadFeedback>();
        pad.Feedback += feedback.Add;

        byte[] Next()
        {
            host.Submit(true, 1, 64);
            return host.Reply(true).Data;
        }

        void Send(params byte[] message)
        {
            host.Submit(false, 1, message.Length, null, message);
            Assert.Equal(0, host.Reply(false).Status);
        }

        void Press(params VirtualButton[] buttons)
        {
            var state = new VirtualState();
            foreach (var button in buttons)
            {
                state.Buttons.Add(button);
            }

            pad.Submit(state, new InputState(), null);
        }

        Assert.Equal([0x04, 0x5E, 0x0B, 0x12, 0x01, 0x00], host.Import()[300..306]);
        Assert.Equal(0x90, host.Get(0x80, 6, 0x03EE, 18).Data[16]);
        Assert.Equal("XGIP10"u8, host.Get(0xC0, 0x90, 0, 40, 4).Data.AsSpan(18, 6));
        host.Set(0, 9, 1, 0);

        // Too early.
        Press(VirtualButton.A);
        var hello = Next();
        Assert.Equal((2, 0x20, 28, 32), (hello[0], hello[1], hello[3], hello.Length));

        Send(4, 0x20, 1, 0);
        var metadata = new List<byte>();
        byte[] part;
        // The last one wants an answer.
        do
        {
            part = Next();
            Assert.Equal((4, part.Length - 6), (part[0], part[3]));
            metadata.AddRange(part[6..]);
        } while ((part[1] & 0x50) != 0x10);

        var total = metadata.Count;
        Assert.Equal(total, metadata[14] | metadata[15] << 8);
        Send(1, 0x20, part[2], 9, 0, 4, 0x20, (byte)total, (byte)(total >> 8), 0, 0, 0, 0);
        Assert.Equal([4, 0xA0, part[2], 0, (byte)(total | 0x80), (byte)(total >> 7)], Next());

        // "start" and the light share a packet.
        Send(5, 0x20, 2, 1, 0, 0x0A, 0x20, 3, 3, 0, 1, 20);
        Assert.Equal([3, 0x20], Next()[..2]);

        Press(VirtualButton.A, VirtualButton.Guide);
        Assert.Equal([1, 0x5B], Next()[4..]);
        Assert.Equal((0x20, 0x10), (Next() is var input ? input[0] : 0, input[4]));

        // Unchanged, so only the release is reported.
        Press(VirtualButton.A, VirtualButton.Guide);
        Press(VirtualButton.A);
        Assert.Equal([0, 0x5B], Next()[4..]);

        Send(9, 0, 1, 9, 0, 0x0F, 20, 10, 40, 30, 255, 0, 0);
        Assert.Equal((102, 51), (feedback[^1].LargeMotor, feedback[^1].LeftTrigger));

        // Another window came to the front.
        Send(5, 0x20, 4, 1, 5);
        Assert.Equal(new PadFeedback(0, 0, null, null), feedback[^1]);

        // For 10 ms.
        Send(9, 0, 2, 9, 0, 0x0F, 0, 0, 50, 0, 1, 0, 0);
        Assert.True(SpinWait.SpinUntil(() => feedback[^1].LargeMotor == 0, 5000));
    }
}
