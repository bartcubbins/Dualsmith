// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

namespace Dualsmith.Core.Emulation;

/// <summary>USB/IP server for a single device. Accepts exactly one connection, from this computer only.</summary>
public sealed class UsbIpServer : IDisposable
{
    public const string BusId = "1-1";

    // The protocol is described in the Linux kernel, Documentation/usb/usbip_protocol.rst. All numbers are big endian.
    // The driver first requests the device by its bus id (import). After that, every message in both directions starts
    // with a 48-byte header:
    //    0  command: Submit, Unlink or the reply to one of them
    //    4  sequence number, repeated in the reply
    //   12  direction, 1 = to the host
    //   16  endpoint
    //   20  replies: status. Unlink: sequence number of the request to cancel
    //   24  data length
    //   28  isochronous: start frame (millisecond)
    //   32  isochronous: number of packets, whose descriptors follow the data
    //   36  replies: number of failed packets
    //   40  setup packet of a control request
    private const ushort Version = 0x0111, ImportRequest = 0x8003, ImportReply = 0x0003;
    private const int Submit = 1, Unlink = 2, SubmitReply = 3, UnlinkReply = 4;
    private const int HeaderLength = 48, MaxTransfer = 1 << 20;

    // Packet descriptor: offset in the data, length, actual length, status. 4 bytes each.
    private const int PacketLength = 16, MaxPackets = 1024;

    // Linux error codes: EPIPE and ECONNRESET.
    private const int Refused = -32, Canceled = -104;

    private readonly UsbDevice _device;
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly object _lock = new();
    // The host polls, but there is no new data.
    private readonly LinkedList<(uint Id, int Endpoint, int Length)> _waiting = new();
    // Sent before the input report, in order.
    private readonly Queue<byte[]> _messages = [];
    private (byte[] Report, long Received)? _unread;
    private Socket? _client;
    private volatile bool _closed;

    // An isochronous transfer with 1 ms packets. It must complete at the same time as on real hardware.
    private sealed record Transfer(
        uint Id, int Endpoint, bool ToHost, int Length, byte[] Packets, bool Accepted, double Start)
    {
        public int Count => Packets.Length / PacketLength;
        public double End => Start + Count;
    }

    // The audio clock of Windows may lag by a full tick, and a transfer must never appear to start in the future.
    private const int ClockTickMs = 16;

    // In order of arrival.
    private readonly LinkedList<Transfer> _transfers = new();
    // End time of the last transfer per endpoint.
    private readonly Dictionary<int, double> _ends = [];
    private readonly AutoResetEvent _hasTransfers = new(false);
    private Thread? _clock;

    public int Port { get; }

    /// <summary>The host has read an input report. The argument is the timestamp of the original report.</summary>
    public event Action<long>? Taken;

    /// <summary>The driver detached the device, or an error occurred.</summary>
    public bool IsClosed => _closed;

    public UsbIpServer(UsbDevice device)
    {
        _device = device;
        _device.MessageReady += Queue;
        _listener.Start(1);
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        new Thread(Run) { IsBackground = true, Name = "Virtual USB", Priority = ThreadPriority.AboveNormal }.Start();
    }

    private void Run()
    {
        try
        {
            var client = _listener.AcceptSocket();
            _listener.Stop();

            lock (_lock)
            {
                if (_closed)
                {
                    client.Dispose();
                    return;
                }

                _client = client;
            }

            client.NoDelay = true;
            client.SendTimeout = 1000;
            // Also handles audio.
            using var priority = AppPlatform.Current.Sound.RaiseThreadPriority();

            if (Import(client))
            {
                Serve(client);
            }
        }
        catch (Exception ex) when (ex is SocketException or IOException or ObjectDisposedException)
        {
            // The connection was closed, for example because emulation was turned off.
        }
        catch (Exception ex)
        {
            ErrorLog.Once("Virtual USB", ex);
        }
        finally
        {
            Dispose();
        }
    }

    private static void Read(Socket client, Span<byte> buffer)
    {
        while (buffer.Length > 0)
        {
            var n = client.Receive(buffer);
            if (n == 0) throw new IOException();
            buffer = buffer[n..];
        }
    }

    private bool Import(Socket client)
    {
        // Version, command, status, then the bus id.
        const int head = 8, busIdLength = 32, aboutDevice = 312;
        var request = new byte[head + busIdLength];
        Read(client, request);
        var askedFor = System.Text.Encoding.ASCII.GetString(request, head, busIdLength).TrimEnd('\0');
        var known = BinaryPrimitives.ReadUInt16BigEndian(request) == Version
            && BinaryPrimitives.ReadUInt16BigEndian(request.AsSpan(2)) == ImportRequest
            && askedFor == BusId;

        var reply = new byte[known ? head + aboutDevice : head];
        BinaryPrimitives.WriteUInt16BigEndian(reply, Version);
        BinaryPrimitives.WriteUInt16BigEndian(reply.AsSpan(2), ImportReply);
        // 4 = no such device.
        reply[7] = (byte)(known ? 0 : 4);

        if (known)
        {
            var d = reply.AsSpan(head);
            // Path, up to 256 bytes.
            System.Text.Encoding.ASCII.GetBytes("/virtual/" + BusId, d);
            System.Text.Encoding.ASCII.GetBytes(BusId, d[256..]);
            // Bus.
            BinaryPrimitives.WriteInt32BigEndian(d[288..], 1);
            // Device.
            BinaryPrimitives.WriteInt32BigEndian(d[292..], 1);
            BinaryPrimitives.WriteInt32BigEndian(d[296..], (int)_device.Speed);
            var (vendor, product, release) = _device.Id;
            BinaryPrimitives.WriteUInt16BigEndian(d[300..], vendor);
            BinaryPrimitives.WriteUInt16BigEndian(d[302..], product);
            BinaryPrimitives.WriteUInt16BigEndian(d[304..], release);
            // Current configuration, number of configurations.
            d[309] = d[310] = 1;
            d[311] = (byte)_device.Interfaces;
        }

        client.Send(reply);
        return known;
    }

    // Handles requests of the driver until it disconnects.
    private void Serve(Socket client)
    {
        var header = new byte[HeaderLength];
        while (true)
        {
            Read(client, header);
            var command = BinaryPrimitives.ReadInt32BigEndian(header);
            var id = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(4));

            if (command == Unlink)
            {
                Cancel(id, BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(20)));
                continue;
            }

            if (command != Submit || !ReadTransfer(client, id, header)) return;
        }
    }

    // Handles one request. Returns false if it is invalid and the connection must be closed.
    private bool ReadTransfer(Socket client, uint id, byte[] header)
    {
        var toHost = BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(12)) != 0;
        var endpoint = BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(16));
        var length = BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(24));
        var packets = BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(32));
        if (length is < 0 or > MaxTransfer || packets > MaxPackets) return false;

        byte[] data = [];
        if (!toHost)
        {
            data = new byte[length];
            Read(client, data);
        }

        // Only audio uses packets. It is answered later by another thread.
        if (packets > 0)
        {
            var list = new byte[packets * PacketLength];
            Read(client, list);
            Schedule(id, endpoint, toHost, length, data, list);
        }
        else if (endpoint == 0)
        {
            Control(id, toHost, length, header.AsSpan(40, 8), data);
        }
        else if (!toHost)
        {
            var ok = _device.Receive(endpoint, data);
            Reply(id, ok ? 0 : Refused, ok ? length : 0, []);
        }
        else if (_device.CanSend(endpoint))
        {
            lock (_lock)
            {
                _waiting.AddLast((id, endpoint, length));
                Deliver();
            }
        }
        else
        {
            Reply(id, Refused, 0, []);
        }

        return true;
    }

    private void Control(uint id, bool toHost, int length, ReadOnlySpan<byte> setup, byte[] data)
    {
        if (_device.Control(setup, data) is not { } answer)
        {
            Reply(id, Refused, 0, []);
        }
        else if (toHost)
        {
            Reply(id, 0, Math.Min(answer.Length, length), answer);
        }
        else
        {
            Reply(id, 0, length, []);
        }
    }

    private static double Now() => AppPlatform.Current.UsbMilliseconds;

    // Passes audio to the device immediately and schedules the reply.
    private void Schedule(uint id, int endpoint, bool toHost, int length, byte[] data, byte[] packets)
    {
        var accepted = true;
        if (!toHost)
        {
            for (var p = packets.AsSpan(); p.Length > 0; p = p[PacketLength..])
            {
                var at = BinaryPrimitives.ReadInt32BigEndian(p);
                var size = BinaryPrimitives.ReadInt32BigEndian(p[4..]);
                accepted &= at >= 0
                    && size >= 0
                    && (long)at + size <= data.Length
                    && _device.Receive(endpoint, data.AsSpan(at, size));
            }
        }

        lock (_lock)
        {
            // A transfer starts where the previous one ended, even if it arrives up to 2 ms late. After a longer gap
            // the timing restarts.
            const double late = 2;
            var now = Now();
            var end = _ends.GetValueOrDefault(endpoint);
            var follows = _transfers.Any(t => t.Endpoint == endpoint) || now >= end && now - end < late;
            var transfer = new Transfer(id, endpoint, toHost, length, packets, accepted, follows ? end : now);

            _ends[endpoint] = transfer.End;
            _transfers.AddLast(transfer);

            if (_clock == null)
            {
                _clock = new Thread(Complete)
                {
                    IsBackground = true,
                    Name = "Virtual USB sound",
                    Priority = ThreadPriority.Highest
                };
                _clock.Start();
            }
        }

        _hasTransfers.Set();
    }

    // Completes every transfer whose time has elapsed.
    private void Complete()
    {
        // A new transfer may be due earlier.
        const double longest = 5;
        try
        {
            using var priority = AppPlatform.Current.Sound.RaiseThreadPriority();
            using var timer = AppPlatform.Current.Sound.CreateTimer();

            while (!_closed)
            {
                double wait;
                lock (_lock)
                {
                    wait = _transfers.Count == 0
                        ? double.PositiveInfinity
                        : _transfers.Min(t => t.End) - Now();
                }

                if (double.IsInfinity(wait))
                {
                    _hasTransfers.WaitOne();
                    continue;
                }

                if (wait > 0)
                {
                    timer.Wait(Math.Min(wait, longest) / 1000);
                    continue;
                }

                lock (_lock)
                {
                    if (_closed || _transfers.MinBy(t => t.End) is not { } done)
                    {
                        // Just cancelled.
                        continue;
                    }

                    _transfers.Remove(done);
                    _client!.Send(Answer(done));
                }
            }
        }
        catch (Exception ex)
        {
            // Usually the connection was closed. An error here must never crash the app.
            if (!_closed && ex is not SocketException)
            {
                ErrorLog.Once("Virtual USB sound", ex);
            }

            Dispose();
        }
    }

    // The header, the data for the host without gaps, and the packet descriptors with the actual lengths.
    private byte[] Answer(Transfer t)
    {
        var data = new byte[t.ToHost ? t.Length : 0];
        var total = 0;
        var errors = 0;

        for (var p = t.Packets.AsSpan(); p.Length > 0; p = p[PacketLength..])
        {
            var room = BinaryPrimitives.ReadInt32BigEndian(p[4..]);
            var got = !t.Accepted ? -1
                : !t.ToHost ? room
                : room < 0 || total + (long)room > data.Length ? -1
                : _device.Stream(t.Endpoint, data.AsSpan(total, room));
            if (got < 0)
            {
                errors++;
            }

            total += Math.Max(got, 0);
            BinaryPrimitives.WriteInt32BigEndian(p[8..], Math.Max(got, 0));
            BinaryPrimitives.WriteInt32BigEndian(p[12..], got < 0 ? Refused : 0);
        }

        var payload = t.ToHost ? total : 0;
        var reply = new byte[HeaderLength + payload + t.Packets.Length];
        BinaryPrimitives.WriteInt32BigEndian(reply, SubmitReply);
        BinaryPrimitives.WriteUInt32BigEndian(reply.AsSpan(4), t.Id);
        BinaryPrimitives.WriteInt32BigEndian(reply.AsSpan(24), total);
        BinaryPrimitives.WriteInt32BigEndian(reply.AsSpan(28), unchecked((int)((long)t.Start - ClockTickMs)));
        BinaryPrimitives.WriteInt32BigEndian(reply.AsSpan(32), t.Count);
        BinaryPrimitives.WriteInt32BigEndian(reply.AsSpan(36), errors);
        data.AsSpan(0, payload).CopyTo(reply.AsSpan(HeaderLength));
        t.Packets.CopyTo(reply, HeaderLength + payload);

        return reply;
    }

    /// <summary>Queues the newest input report. Replaces one that has not been read yet.</summary>
    /// <param name="report">Null if the input has not changed.</param>
    /// <param name="received">Arrival time of the original report.</param>
    /// <exception cref="IOException">The driver has disconnected.</exception>
    public void Send(byte[]? report, long received)
    {
        lock (_lock)
        {
            if (_closed)
            {
                throw new IOException(Loc.T("emulation.TheVirtualControllerWasDisconnected"));
            }

            if (report == null) return;

            _unread = (report, received);
            Deliver();
        }
    }

    private void Queue(byte[] message)
    {
        lock (_lock)
        {
            if (_closed) return;

            _messages.Enqueue(message);
            try
            {
                Deliver();
            }
            catch (SocketException)
            {
                // The driver has just disconnected. Run notices it as well.
            }
        }
    }

    // Answers one poll of the host, if there is something new.
    private void Deliver()
    {
        if (_messages.Count == 0 && _unread == null) return;

        var next = _waiting.FirstOrDefault(w => w.Endpoint == _device.InputEndpoint);
        if (next == default) return;

        _waiting.Remove(next);
        if (_messages.TryDequeue(out var message))
        {
            Reply(next.Id, 0, Math.Min(message.Length, next.Length), message);
        }
        else if (_unread is var (report, received))
        {
            _unread = null;
            Reply(next.Id, 0, Math.Min(report.Length, next.Length), report);
            Taken?.Invoke(received);
        }
    }

    private void Cancel(uint id, uint target)
    {
        lock (_lock)
        {
            var node = _waiting.First;
            while (node != null && node.Value.Id != target)
            {
                node = node.Next;
            }

            if (node != null)
            {
                _waiting.Remove(node);
            }

            var transfer = _transfers.FirstOrDefault(t => t.Id == target);
            if (transfer != null)
            {
                _transfers.Remove(transfer);
            }

            var reply = new byte[HeaderLength];
            BinaryPrimitives.WriteInt32BigEndian(reply, UnlinkReply);
            BinaryPrimitives.WriteUInt32BigEndian(reply.AsSpan(4), id);
            // 0 = already answered.
            BinaryPrimitives.WriteInt32BigEndian(reply.AsSpan(20), node != null || transfer != null ? Canceled : 0);
            _client!.Send(reply);
        }
    }

    // Data: only the first length bytes are sent. May be empty.
    private void Reply(uint id, int status, int length, ReadOnlySpan<byte> data)
    {
        var payload = data.IsEmpty ? 0 : length;
        var reply = new byte[HeaderLength + payload];
        BinaryPrimitives.WriteInt32BigEndian(reply, SubmitReply);
        BinaryPrimitives.WriteUInt32BigEndian(reply.AsSpan(4), id);
        BinaryPrimitives.WriteInt32BigEndian(reply.AsSpan(20), status);
        BinaryPrimitives.WriteInt32BigEndian(reply.AsSpan(24), length);
        // Not isochronous.
        BinaryPrimitives.WriteInt32BigEndian(reply.AsSpan(32), -1);
        data[..payload].CopyTo(reply.AsSpan(HeaderLength));

        lock (_lock)
        {
            _client!.Send(reply);
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_closed) return;

            _closed = true;
            _client?.Dispose();
        }

        _hasTransfers.Set();
        _listener.Stop();
    }
}
