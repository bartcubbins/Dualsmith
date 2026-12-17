// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using Dualsmith.Core;
using Dualsmith.Platform;
using Xunit;

namespace Dualsmith.Tests;

/// <summary>Parts of the Windows app that need no window.</summary>
public class WindowsTests
{
    [Fact]
    public void FindsSoundOfController()
    {
        Guid first = Guid.NewGuid(), second = Guid.NewGuid();
        (string, Guid?)[] found = [("a", first), ("b", second), ("c", null)];
        Assert.Equal(["b"], MicrophoneRecorder.OfContainer(found, second));
        Assert.Empty(MicrophoneRecorder.OfContainer(found, Guid.NewGuid()));
        Assert.Equal(3, MicrophoneRecorder.OfContainer(found, null).Count);
    }

    [Fact]
    public void ParsesEndpointId() =>
        Assert.Equal(
            "{0.0.0.00000000}.{12-ab}",
            AudioOutputs.EndpointId(@"\\?\SWD#MMDEVAPI#{0.0.0.00000000}.{12-ab}#{e6327cad}"));

    /// <summary>Some windows deny access to their process.</summary>
    [Fact]
    public void SkipsUnnamedPrograms() =>
        Assert.DoesNotContain(AppPlatform.Current.Programs.Open(), p => p.Program == "");

    // Not Environment.TickCount64, which stops while the computer sleeps, unlike the USB clock.
    [DllImport("kernel32.dll")]
    private static extern long GetTickCount64();

    [Fact]
    public void UsbClockMatchesWindows() =>
        Assert.InRange(AppPlatform.Current.UsbMilliseconds - GetTickCount64(), -100, 1000);

    /// <summary>Offsets from the header of the driver, so that accidental changes are noticed.</summary>
    [Fact]
    public void DriverRequestLayout()
    {
        var r = UsbIpDriver.PlugInRequest(50123);
        Assert.Equal((1124, 1124), (r.Length, BinaryPrimitives.ReadInt32LittleEndian(r)));

        string Text(int at) => Encoding.ASCII.GetString(r, at, Array.IndexOf(r, (byte)0, at) - at);

        Assert.Equal(("1-1", "50123", "127.0.0.1", ""), (Text(12), Text(44), Text(76), Text(1104)));
        Assert.Equal(1, r[1120]);
    }

    [Theory]
    [InlineData(@"C:\Program Files\USBip\unins000.exe", true)]
    [InlineData(@"C:\Program Files\USBip\evil.exe", false)]
    [InlineData(@"C:\Program Files\..\Temp\unins000.exe", false)]
    [InlineData(@"C:\Temp\unins000.exe", false)]
    [InlineData(@"C:\Program Files\USBip\unins000.exe"" & evil.exe", false)]
    public void RunsOnlyKnownUninstaller(string path, bool ok)
    {
        DriverRemoval.Entry[] programs =
        [
            new("Other_is1", "USBip", "Somebody", @"""C:\Program Files\Other\unins000.exe"""),
            new("{199505b0-b93d-4521-a8c7-897818e0205a}_is1", "USBip version 0.9.8.1", "", $"\"{path}\""),
        ];
        Assert.Equal(ok ? path : null, DriverRemoval.FindUsbIp(programs, @"C:\Program Files"));
    }
}
