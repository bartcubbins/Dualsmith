// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;
using Microsoft.Win32.SafeHandles;

namespace Dualsmith.Platform;

/// <summary>
/// Client for the driver usbip-win2 (https://github.com/vadimgrn/usbip-win2), which connects to
/// <see cref="UsbIpServer"/> in this process and exposes its device as a USB device. Does not require administrator
/// rights.
/// </summary>
public static class UsbIpDriver
{
    // Layout and codes from include/usbip/vhci.h of version 0.9.8. The driver rejects requests of any other size.
    // PlugIn is the code of "once", without automatic reconnect.
    private const uint PlugIn = 0x22E018;
    private const uint PlugOut = 0x22E004;

    private const int
        RequestLength = 1124,
        PortOffset = 4,
        BusIdOffset = 12,
        ServiceOffset = 44,
        HostOffset = 76,
        EventsOffset = 1120;

    private const string Missing = "emulation.TheUsbDriverIsNotInstalled";

    private static Guid _interface = new("B4030C06-DC5F-4FCC-87EB-E5515A0935C0");

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_Interface_List_SizeW(
        out uint length, ref Guid interfaceClass, string? device, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_Interface_ListW(
        ref Guid interfaceClass, string? device, [Out] char[] buffer, uint length, uint flags);

    private static string? Path()
    {
        if (CM_Get_Device_Interface_List_SizeW(out var length, ref _interface, null, 0) != 0 || length < 2)
        {
            return null;
        }

        var buffer = new char[length];
        if (CM_Get_Device_Interface_ListW(ref _interface, null, buffer, length, 0) != 0)
        {
            return null;
        }

        var path = new string(buffer, 0, Array.IndexOf(buffer, '\0'));
        return path == "" ? null : path;
    }

    private static SafeFileHandle? Open() => Path() is not { } path
        ? null
        : Native.CreateFile(path, Native.GENERIC_READ | Native.GENERIC_WRITE,
            Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero);

    public static bool IsAvailable(out string error)
    {
        using var h = Open();
        error = h switch
        {
            null => Missing,
            { IsInvalid: true } => Loc.F("emulation.TheUsbDriverIsUnavailable", Marshal.GetLastWin32Error()),
            _ => "",
        };
        return error == "";
    }

    public static byte[] PlugInRequest(int tcpPort)
    {
        var r = new byte[RequestLength];
        BinaryPrimitives.WriteInt32LittleEndian(r, r.Length);
        Encoding.ASCII.GetBytes(UsbIpServer.BusId, r.AsSpan(BusIdOffset));
        Encoding.ASCII.GetBytes(
            tcpPort.ToString(System.Globalization.CultureInfo.InvariantCulture), r.AsSpan(ServiceOffset));
        Encoding.ASCII.GetBytes("127.0.0.1", r.AsSpan(HostOffset));
        // Use the low latency receive mode. The default one can cause a blue screen in 0.9.8.1 (issue 209).
        r[EventsOffset] = 1;

        return r;
    }

    /// <summary>Returns the USB port number, which is needed for detaching.</summary>
    public static int Attach(int tcpPort)
    {
        using var h = Open();
        if (h is not { IsInvalid: false })
        {
            throw new IOException(Loc.T(Missing));
        }

        var request = PlugInRequest(tcpPort);
        var reply = new byte[PortOffset + 4];
        if (!Native.DeviceIoControl(h, PlugIn, request, request.Length, reply, reply.Length, out _, IntPtr.Zero))
        {
            throw new IOException(Loc.F("emulation.TheUsbDriverRefused", $"0x{Marshal.GetLastWin32Error():X}"));
        }

        return BinaryPrimitives.ReadInt32LittleEndian(reply.AsSpan(PortOffset));
    }

    public static void Detach(int port)
    {
        if (port <= 0)
        {
            // 0 means "all ports", including those of other programs.
            return;
        }

        using var h = Open();
        if (h is not { IsInvalid: false }) return;

        var request = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(request, request.Length);
        BinaryPrimitives.WriteInt32LittleEndian(request.AsSpan(4), port);
        Native.DeviceIoControl(h, PlugOut, request, request.Length, null, 0, out _, IntPtr.Zero);
    }
}

/// <summary>
/// Creates all virtual controllers: Xbox 360, Xbox Series, DualShock 4 and a wired DualSense, which lets games use
/// triggers, light, audio and haptics while the physical controller is connected over Bluetooth.
/// </summary>
public sealed class UsbIpBackend : IVirtualPadBackend
{
    public bool IsAvailable(out string error) => UsbIpDriver.IsAvailable(out error);

    public IVirtualPad Create(EmulationTarget target, DualSenseDevice? device) =>
        UsbIpPad.PlugIn(target, device, UsbIpDriver.Attach, UsbIpDriver.Detach);

    public void Dispose() { }
}
