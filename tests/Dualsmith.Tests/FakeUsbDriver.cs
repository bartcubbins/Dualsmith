// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Dualsmith.Core.Emulation;
using Xunit;

namespace Dualsmith.Tests;

/// <summary>Simulates the USB/IP driver.</summary>
internal sealed class FakeUsbDriver : IDisposable
{
    private readonly Socket _socket = new(
        AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true, ReceiveTimeout = 5000 };

    private uint _number;

    public FakeUsbDriver(int port) => _socket.Connect(IPAddress.Loopback, port);

    public byte[] Read(int length)
    {
        var b = new byte[length];
        for (var done = 0; done < length;)
        {
            var n = _socket.Receive(b.AsSpan(done));
            if (n == 0) throw new IOException();
            done += n;
        }

        return b;
    }

    /// <summary>For requests that a real driver would never send.</summary>
    public void Send(ReadOnlySpan<byte> bytes) => _socket.Send(bytes);

    /// <summary>Waits until the server closes the connection.</summary>
    public void WaitForEnd()
    {
        try
        {
            Assert.Equal(0, _socket.Receive(new byte[1]));
        }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionReset)
        {
        }
    }

    public byte[] Import(string busId = UsbIpServer.BusId)
    {
        var r = new byte[40];
        r[0] = 0x01;
        r[1] = 0x11;
        r[2] = 0x80;
        r[3] = 0x03;
        Encoding.ASCII.GetBytes(busId, r.AsSpan(8));
        _socket.Send(r);

        var header = Read(8);
        Assert.Equal([0x01, 0x11, 0x00, 0x03], header[..4]);
        return header[7] != 0 ? header : Read(312);
    }

    public uint Submit(bool toHost, int endpoint, int length, byte[]? setup = null, byte[]? data = null)
    {
        var r = new byte[48 + (data?.Length ?? 0)];
        r[3] = 1;
        BinaryPrimitives.WriteUInt32BigEndian(r.AsSpan(4), ++_number);
        r[15] = (byte)(toHost ? 1 : 0);
        r[19] = (byte)endpoint;
        BinaryPrimitives.WriteInt32BigEndian(r.AsSpan(24), length);
        setup?.CopyTo(r, 40);
        data?.CopyTo(r, 48);
        _socket.Send(r);

        return _number;
    }

    /// <summary>Isochronous transfer with packets of one millisecond.</summary>
    public uint SubmitSound(bool toHost, int endpoint, int packets, int packetLength, byte[]? data = null)
    {
        var r = new byte[48 + (data?.Length ?? 0) + packets * 16];
        r[3] = 1;
        BinaryPrimitives.WriteUInt32BigEndian(r.AsSpan(4), ++_number);
        r[15] = (byte)(toHost ? 1 : 0);
        r[19] = (byte)endpoint;
        BinaryPrimitives.WriteInt32BigEndian(r.AsSpan(24), packets * packetLength);
        BinaryPrimitives.WriteInt32BigEndian(r.AsSpan(32), packets);
        data?.CopyTo(r, 48);

        for (var i = 0; i < packets; i++)
        {
            var p = r.AsSpan(r.Length - (packets - i) * 16);
            BinaryPrimitives.WriteInt32BigEndian(p, i * packetLength);
            BinaryPrimitives.WriteInt32BigEndian(p[4..], packetLength);
        }

        _socket.Send(r);
        return _number;
    }

    public (uint Number, int StartFrame, int Errors, byte[] Data, (int Offset, int Actual, int Status)[] Packets)
        SoundReply(bool toHost)
    {
        var h = Read(48);

        int At(int i) => BinaryPrimitives.ReadInt32BigEndian(h.AsSpan(i));

        Assert.Equal((3, 0), (At(0), At(20)));
        var data = toHost ? Read(At(24)) : [];
        var list = Read(At(32) * 16);

        int Of(int i, int at) => BinaryPrimitives.ReadInt32BigEndian(list.AsSpan(i * 16 + at));

        var packets = Enumerable.Range(0, At(32)).Select(i => (Of(i, 0), Of(i, 8), Of(i, 12))).ToArray();
        Assert.Equal(At(24), packets.Sum(p => p.Item2));
        return (BinaryPrimitives.ReadUInt32BigEndian(h.AsSpan(4)), At(28), At(36), data, packets);
    }

    public int Set(byte type, byte request, int value, int index, byte[]? data = null)
    {
        Submit(
            false,
            0,
            data?.Length ?? 0,
            [
                type, request, (byte)value, (byte)(value >> 8), (byte)index, (byte)(index >> 8),
                (byte)(data?.Length ?? 0), 0
            ],
            data);
        return Reply(false).Status;
    }

    public uint Unlink(uint target)
    {
        var r = new byte[48];
        r[3] = 2;
        BinaryPrimitives.WriteUInt32BigEndian(r.AsSpan(4), ++_number);
        BinaryPrimitives.WriteUInt32BigEndian(r.AsSpan(20), target);
        _socket.Send(r);

        return _number;
    }

    public (int Command, uint Number, int Status, byte[] Data) Reply(bool withData)
    {
        var h = Read(48);
        var length = BinaryPrimitives.ReadInt32BigEndian(h.AsSpan(24));
        return (h[3], BinaryPrimitives.ReadUInt32BigEndian(
            h.AsSpan(4)), BinaryPrimitives.ReadInt32BigEndian(h.AsSpan(20)), withData
            ? Read(length)
            : []);
    }

    public (int Status, byte[] Data) Get(byte type, byte request, int value, int length, int index = 0)
    {
        var number = Submit(
            true,
            0,
            length,
            [
                type, request, (byte)value, (byte)(value >> 8), (byte)index, (byte)(index >> 8),
                (byte)length, (byte)(length >> 8)
            ]);
        var reply = Reply(true);
        Assert.Equal((3, number), (reply.Command, reply.Number));

        return (reply.Status, reply.Data);
    }

    public void Dispose() => _socket.Dispose();
}
