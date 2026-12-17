// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;

namespace Dualsmith.Core.Remote;

/// <summary>Discovery over UDP broadcast. Only PCs with remote control enabled respond.</summary>
public static class RemoteSearch
{
    private static ReadOnlySpan<byte> Question => "Dualsmith?"u8;
    private const int NonceLength = 8;

    // The request is larger than the reply, which prevents amplification attacks.
    private const int QuestionLength = 400;

    /// <summary>Responds to discovery requests until stopped.</summary>
    public static async Task Answer(Socket socket, Func<FoundPc> about, CancellationToken stop)
    {
        var buffer = new byte[1024];
        while (!stop.IsCancellationRequested)
        {
            try
            {
                var got = await socket.ReceiveFromAsync(
                    buffer, SocketFlags.None, new IPEndPoint(IPAddress.Any, 0), stop);
                var from = (IPEndPoint)got.RemoteEndPoint;
                if (got.ReceivedBytes < QuestionLength
                    || !buffer.AsSpan().StartsWith(Question)
                    || !RemoteProtocol.IsLocal(from.Address))
                {
                    continue;
                }

                byte[] answer =
                [
                    .. buffer.AsSpan(Question.Length, NonceLength),
                    .. JsonSerializer.SerializeToUtf8Bytes(about(), RemoteJson.Default.FoundPc)
                ];
                if (answer.Length <= QuestionLength)
                {
                    await socket.SendToAsync(answer, SocketFlags.None, from, stop);
                }
            }
            catch (SocketException)
            {
                // Windows reports here that a phone has already closed its socket.
            }
        }
    }

    /// <summary>Sends several broadcasts, because phones may drop them.</summary>
    public static async Task Find(
        Action<FoundPc, IPAddress> found,
        CancellationToken stop,
        int port = RemoteProtocol.Port,
        IPAddress[]? where = null)
    {
        using var socket = new Socket(
            AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { EnableBroadcast = true };
        socket.Bind(new IPEndPoint(IPAddress.Any, 0));
        var question = new byte[QuestionLength];
        Question.CopyTo(question);
        var nonce = RandomNumberGenerator.GetBytes(NonceLength);

        nonce.CopyTo(question, Question.Length);

        async Task SendRequests()
        {
            for (var i = 0; !stop.IsCancellationRequested; i++)
            {
                foreach (var address in where ?? GetBroadcastAddresses())
                {
                    try
                    {
                        await socket.SendToAsync(question, SocketFlags.None, new IPEndPoint(address, port), stop);
                    }
                    catch (SocketException)
                    {
                        // Not supported by this network, try the others.
                    }
                }

                await Task.Delay(i < 5 ? 400 : 2000, stop);
            }
        }

        async Task Listen()
        {
            var buffer = new byte[1024];
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    var got = await socket.ReceiveFromAsync(
                        buffer, SocketFlags.None, new IPEndPoint(IPAddress.Any, 0), stop);
                    var answer = buffer.AsMemory(0, got.ReceivedBytes);
                    if (answer.Length <= NonceLength || !answer.Span.StartsWith(nonce)) continue;

                    if (JsonSerializer.Deserialize(
                        answer.Span[NonceLength..],
                        RemoteJson.Default.FoundPc) is { Name: not null, Id: not null, Port: > 0 and < 65536 } pc)
                    {
                        found(pc, ((IPEndPoint)got.RemoteEndPoint).Address);
                    }
                }
                catch (Exception ex) when (ex is SocketException or JsonException)
                {
                    // Not a reply to our request.
                }
            }
        }

        try
        {
            await Task.WhenAll(SendRequests(), Listen());
        }
        catch (OperationCanceledException)
        {
            // Found or timed out.
        }
    }

    // The global broadcast address and the one of each network, because some routers only forward one of them.
    private static IPAddress[] GetBroadcastAddresses() =>
    [
        .. Networks()
            .Select(n => n.Address.GetAddressBytes().Zip(n.Mask.GetAddressBytes(), (x, y) => (byte)(x | ~y)))
            .Select(a => new IPAddress([.. a]))
            .Prepend(IPAddress.Broadcast)
            .Distinct()
    ];

    /// <summary>
    /// True if none of the addresses is in a local subnet, so they are probably unreachable. Also false if unknown.
    /// </summary>
    public static bool IsElsewhere(params string[] addresses)
    {
        var own = Networks();
        var all = addresses
            .Select(a => IPAddress.TryParse(a, out var ip) ? ip : null)
            .OfType<IPAddress>()
            .ToArray();

        return own.Count > 0
            && all.Length > 0
            && !all.Any(a => own.Any(n => RemoteProtocol.IsSameNetwork(a, n.Address, n.Mask)));
    }

    // The local addresses with their masks. Empty if they cannot be determined.
    private static List<(IPAddress Address, IPAddress Mask)> Networks()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address))
                .Select(a => (a.Address, Mask: a.IPv4Mask))
                .Where(a => a.Mask is { } m && !m.Equals(IPAddress.Any) && !m.Equals(IPAddress.Broadcast))
                .ToList();
        }
        catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException
            or NotImplementedException)
        {
            return [];
        }
    }
}
