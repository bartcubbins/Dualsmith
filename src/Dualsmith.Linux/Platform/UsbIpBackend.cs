// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;

namespace Dualsmith.Platform;

/// <summary>
/// Virtual wired DualSense. Uses the kernel module vhci-hcd, which is controlled through files in /sys that are
/// normally only writable by root.
/// </summary>
internal sealed class UsbIpBackend : IVirtualPadBackend
{
    private const string Folder = "/sys/devices/platform/vhci_hcd.0";

    public string Name => "USB/IP";

    public bool IsAvailable(out string error)
    {
        error = Libc.CanWrite($"{Folder}/attach") ? "" : "emulation.NoAccessToVirtualUsb";
        return error == "";
    }

    public IVirtualPad Create(EmulationTarget target, DualSenseDevice? device) =>
        target == EmulationTarget.DualSense && device != null
            ? UsbIpPad.PlugIn(target, device, Attach, Detach)
            : throw new ArgumentOutOfRangeException(nameof(target));

    private const ushort Version = 0x0111, ImportRequest = 0x8003, ImportReply = 0x0003;
    private const int HeadLength = 8, BusIdLength = 32, DeviceLength = 312;
    // In the device description: bus, device number, speed.
    private const int NumbersOffset = 288;

    // Requests the device from the server like "usbip attach" and passes the socket to the kernel. Returns port number
    // plus one, because 0 is a valid port.
    private static int Attach(int tcpPort)
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.NoDelay = true;
        socket.ReceiveTimeout = socket.SendTimeout = 5000;
        socket.Connect(IPAddress.Loopback, tcpPort);

        var request = new byte[HeadLength + BusIdLength];
        BinaryPrimitives.WriteUInt16BigEndian(request, Version);
        BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(2), ImportRequest);
        Encoding.ASCII.GetBytes(UsbIpServer.BusId, request.AsSpan(HeadLength));
        socket.Send(request);

        var reply = new byte[HeadLength + DeviceLength];
        for (var got = 0; got < reply.Length;)
        {
            var part = socket.Receive(reply.AsSpan(got));
            if (part == 0)
            {
                throw new IOException(Loc.T("emulation.TheVirtualControllerWasDisconnected"));
            }

            got += part;
        }

        if (BinaryPrimitives.ReadUInt16BigEndian(reply.AsSpan(2)) != ImportReply
            || BinaryPrimitives.ReadInt32BigEndian(reply.AsSpan(4)) != 0)
        {
            throw new IOException(Loc.T("emulation.TheVirtualControllerWasDisconnected"));
        }

        uint Number(int at) => BinaryPrimitives.ReadUInt32BigEndian(reply.AsSpan(HeadLength + at));

        // The kernel takes over the connection, so our descriptor can be closed. The socket must not have a timeout.
        socket.ReceiveTimeout = socket.SendTimeout = 0;
        var device = Number(NumbersOffset) << 16 | Number(NumbersOffset + 4);
        var port = SystemFiles.FreePort(File.ReadLines($"{Folder}/status"));
        File.WriteAllText(
            $"{Folder}/attach",
            string.Create(
                CultureInfo.InvariantCulture, $"{port} {socket.Handle} {device} {Number(NumbersOffset + 8)}"));

        return port + 1;
    }

    private static void Detach(int port)
    {
        if (port <= 0) return;

        try
        {
            File.WriteAllText($"{Folder}/detach", (port - 1).ToString(CultureInfo.InvariantCulture));
        }
        catch (IOException)
        {
            // Already detached.
        }
    }

    public void Dispose() { }
}
