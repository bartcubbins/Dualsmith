// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;
using Xunit;

namespace Dualsmith.Tests;

/// <summary>Damaged and foreign data must end the connection at most, but never the app.</summary>
public class UsbIpServerTests
{
    private const int Submit = 1;

    private static UsbDevice Device(EmulationTarget target) => target switch
    {
        EmulationTarget.DualShock4 => new WiredDualShock4(new VirtualDualShock4(null, null)),
        EmulationTarget.Xbox360 => new VirtualXbox360(),
        EmulationTarget.XboxSeries => new VirtualXboxSeries(),
        _ => new VirtualDualSense(VirtualDualSense.ReadFeatures(_ => null))
    };

    private static byte[] Header(int command, int endpoint, int length, int packets)
    {
        var r = new byte[48];
        BinaryPrimitives.WriteInt32BigEndian(r, command);
        BinaryPrimitives.WriteInt32BigEndian(r.AsSpan(4), 1);
        BinaryPrimitives.WriteInt32BigEndian(r.AsSpan(16), endpoint);
        BinaryPrimitives.WriteInt32BigEndian(r.AsSpan(24), length);
        BinaryPrimitives.WriteInt32BigEndian(r.AsSpan(32), packets);
        return r;
    }

    private static void AssertClosed(UsbIpServer server)
    {
        Assert.True(SpinWait.SpinUntil(() => server.IsClosed, 5000));
        Assert.Throws<IOException>(() => server.Send(new byte[64], 0));
    }

    [Theory]
    [InlineData(7, 0, 0)] // unknown command
    [InlineData(Submit, -1, 0)]
    [InlineData(Submit, int.MaxValue, 0)]
    [InlineData(Submit, 0, int.MaxValue)]
    public void InvalidRequestEndsConnection(int command, int length, int packets)
    {
        using var server = new UsbIpServer(Device(EmulationTarget.DualSense));
        using var driver = new FakeUsbDriver(server.Port);
        driver.Import();

        driver.Send(Header(command, 1, length, packets));

        driver.WaitForEnd();
        AssertClosed(server);
    }

    /// <summary>The driver was removed in the middle of a transfer.</summary>
    [Theory]
    [InlineData(20)]
    [InlineData(48)]
    [InlineData(60)]
    public void UnfinishedRequestEndsConnection(int sent)
    {
        using var server = new UsbIpServer(Device(EmulationTarget.DualSense));
        using (var driver = new FakeUsbDriver(server.Port))
        {
            driver.Import();
            byte[] request = [.. Header(Submit, 3, 48, 0), .. new byte[48]];
            driver.Send(request.AsSpan(0, sent));
        }

        AssertClosed(server);
    }

    /// <summary>The port is open to every program on this computer.</summary>
    [Fact]
    public void RefusesOtherProtocols()
    {
        using var server = new UsbIpServer(Device(EmulationTarget.DualSense));
        using var browser = new FakeUsbDriver(server.Port);

        browser.Send("GET / HTTP/1.1\r\nHost: localhost\r\n\r\n....."u8);

        Assert.Equal(4, browser.Read(8)[7]);
        AssertClosed(server);
    }

    /// <summary>Any program may send control requests to a USB device.</summary>
    [Theory]
    [InlineData(EmulationTarget.DualSense)]
    [InlineData(EmulationTarget.DualShock4)]
    [InlineData(EmulationTarget.Xbox360)]
    [InlineData(EmulationTarget.XboxSeries)]
    public void SurvivesAnyControlRequest(EmulationTarget target)
    {
        using var server = new UsbIpServer(Device(target));
        using var driver = new FakeUsbDriver(server.Port);
        driver.Import();
        var random = new Random(1);
        byte[] types = [0x00, 0x01, 0x02, 0x21, 0x40, 0x80, 0x81, 0x82, 0xA1, 0xC0];

        for (var i = 0; i < 4000; i++)
        {
            var type = types[random.Next(types.Length)];
            var (request, value, index) = ((byte)random.Next(16), random.Next(0x400), random.Next(0x700));
            if ((type & 0x80) != 0)
            {
                var length = random.Next(80);
                Assert.InRange(driver.Get(type, request, value, length, index).Data.Length, 0, length);
            }
            else
            {
                var data = new byte[random.Next(70)];
                random.NextBytes(data);
                driver.Set(type, request, value, index, data);
            }
        }

        Assert.Equal(18, driver.Get(0x80, 6, 0x0100, 18).Data.Length);
    }

    /// <summary>The offsets come from outside, and must not lead out of the buffer.</summary>
    [Theory]
    [InlineData(-1, 4)]
    [InlineData(0, 5)]
    [InlineData(4, 1)]
    [InlineData(int.MaxValue, int.MaxValue)]
    [InlineData(0, -1)]
    public void RejectsPacketsOutsideOfData(int offset, int length)
    {
        using var server = new UsbIpServer(Device(EmulationTarget.DualSense));
        using var driver = new FakeUsbDriver(server.Port);
        driver.Import();
        // Opens the speaker.
        driver.Set(0x01, 11, 1, 1);

        var packet = new byte[16];
        BinaryPrimitives.WriteInt32BigEndian(packet, offset);
        BinaryPrimitives.WriteInt32BigEndian(packet.AsSpan(4), length);
        driver.Send([.. Header(Submit, 1, 4, 1), .. new byte[4], .. packet]);

        Assert.Equal(1, driver.SoundReply(false).Errors);
        Assert.Equal(18, driver.Get(0x80, 6, 0x0100, 18).Data.Length);
    }
}
