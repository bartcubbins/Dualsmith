// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using Dualsmith.Core.Remote;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Overlay;

/// <summary>
/// Web server for the OBS overlay. Only reachable from this PC, and requests from other web sites are rejected, see
/// <see cref="IsAllowed"/>.
/// </summary>
/// <param name="pad">Returns the controller to show, null if there is none.</param>
/// <param name="port">Overrides the settings, only used in tests.</param>
public sealed class OverlayServer(Func<IOverlayPad?> pad, OverlaySettings settings, int? port = null)
    : IOverlayServer, IDisposable
{
    private const int MaxPages = 16, MaxHeader = 16 * 1024;

    // At most 60 frames per second. Also redraws without reports, because the light may have changed, and checks the
    // settings and the selected controller periodically.
    private const int FrameMs = 15, SilentMs = 50, CheckMs = 200;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly object _lock = new();
    private CancellationTokenSource? _stop;
    private Socket? _listener;
    private int _connections, _viewers;
    private int? _openPort;

    public RemoteServerState State { get; private set; }
    public string Error { get; private set; } = "";
    public int ActualPort => _openPort ?? port ?? settings.Port;

    /// <summary>Number of connected pages.</summary>
    public int Viewers => Volatile.Read(ref _viewers);

    public string Address => $"http://127.0.0.1:{ActualPort}/";

    /// <inheritdoc/>
    public event Action? Changed;

    /// <summary>Call when a phone has changed the settings.</summary>
    public void SettingsChanged() => Changed?.Invoke();

    public void Start()
    {
        lock (_lock)
        {
            if (_stop != null) return;

            var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                listener.Bind(new IPEndPoint(IPAddress.Loopback, ActualPort));
                listener.Listen(8);
                _openPort = ((IPEndPoint)listener.LocalEndPoint!).Port;
                _listener = listener;
                _stop = new CancellationTokenSource();

                var stop = _stop.Token;
                Task.Run(() => Accept(listener, stop), CancellationToken.None);
                State = RemoteServerState.Listening;
                Error = "";
            }
            catch (Exception ex)
            {
                listener.Dispose();
                var why = (ex as SocketException)?.SocketErrorCode;
                State = why is SocketError.AddressAlreadyInUse or SocketError.AccessDenied
                    ? RemoteServerState.PortIsTaken
                    : RemoteServerState.Failed;
                Error = ex.Message;
                Journal.Note($"The overlay did not start: {ex.Message}");
            }
        }

        Changed?.Invoke();
    }

    public void Stop()
    {
        CancellationTokenSource? stop;
        lock (_lock)
        {
            stop = _stop;
            _stop = null;
            _openPort = null;
            State = RemoteServerState.Off;
        }

        stop?.Cancel();
        // Releases the port immediately.
        _listener?.Dispose();
        Changed?.Invoke();
    }

    public void Dispose() => Stop();

    private async Task Accept(Socket listener, CancellationToken stop)
    {
        using (listener)
        {
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    var socket = await listener.AcceptAsync(stop);
                    if (Volatile.Read(ref _connections) >= MaxPages)
                    {
                        socket.Dispose();
                        continue;
                    }

                    Interlocked.Increment(ref _connections);
                    _ = Task.Run(() => Serve(socket, stop), CancellationToken.None);
                }
                catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
                {
                    return;
                }
                catch (SocketException)
                {
                    // The client closed the connection.
                }
            }
        }
    }

    private async Task Serve(Socket socket, CancellationToken stop)
    {
        try
        {
            socket.NoDelay = true;
            await using var stream = new NetworkStream(socket, ownsSocket: true);
            var head = await ReadHead(stream, stop).WaitAsync(Patience, stop);
            if (head == null) return;
            await Answer(stream, head, stop);
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException
            or TimeoutException
                or WebSocketException or ObjectDisposedException)
        {
            // The page was closed or the overlay was turned off.
        }
        finally
        {
            Interlocked.Decrement(ref _connections);
        }
    }

    public sealed record Request(string Method, string Path, IReadOnlyDictionary<string, string> Headers);

    private static async Task<Request?> ReadHead(Stream stream, CancellationToken stop)
    {
        var buffer = new byte[MaxHeader];
        var length = 0;
        while (length < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(length), stop);
            if (read == 0) return null;

            length += read;
            var end = buffer.AsSpan(0, length).IndexOf("\r\n\r\n"u8);
            if (end >= 0) return Parse(Encoding.Latin1.GetString(buffer, 0, end));
        }

        return null;
    }

    public static Request? Parse(string head)
    {
        var lines = head.Split("\r\n");
        if (lines[0].Split(' ') is not [var method, var path, _]) return null;

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.Skip(1))
        {
            var colon = line.IndexOf(':');
            if (colon > 0)
            {
                headers[line[..colon]] = line[(colon + 1)..].Trim();
            }
        }

        return new Request(method, path, headers);
    }

    /// <summary>
    /// Protects against DNS rebinding (checks Host) and web sockets opened by other web sites (checks Origin).
    /// </summary>
    public static bool IsAllowed(Request r, int port)
    {
        string[] own = [$"127.0.0.1:{port}", $"localhost:{port}"];

        bool IsOwn(string? address) => own.Contains(address, StringComparer.OrdinalIgnoreCase);

        return IsOwn(r.Headers.GetValueOrDefault("Host"))
            && (!r.Headers.TryGetValue("Origin", out var origin) || IsOwn(origin.Replace("http://", "")));
    }

    private async Task Answer(Stream stream, Request r, CancellationToken stop)
    {
        if (!IsAllowed(r, ActualPort))
        {
            await Send(stream, "403 Forbidden", "text/plain", "Forbidden"u8.ToArray(), stop);
            return;
        }

        if (r.Method != "GET")
        {
            await Send(stream, "405 Method Not Allowed", "text/plain", "GET only"u8.ToArray(), stop);
            return;
        }

        var (path, query) = r.Path.Split('?', 2) is [var p, var q] ? (p, q) : (r.Path, "");
        switch (path)
        {
            case "/":
                using (var page = new StreamReader(Resource("Overlay.html")))
                {
                    var html = (await page.ReadToEndAsync(stop)).Replace(
                        "{NeedsWebGl}", WebUtility.HtmlEncode(Loc.T("overlay.NeedsWebGl")));
                    await Send(stream, "200 OK", "text/html; charset=utf-8", Encoding.UTF8.GetBytes(html), stop);
                }

                break;
            case "/Pad.vert" or "/Pad.frag" or "/Glow.vert" or "/Glow.frag":
                using (var shader = new StreamReader(Resource(path[1..])))
                {
                    await Send(
                        stream,
                        "200 OK",
                        "text/plain; charset=utf-8",
                        Encoding.UTF8.GetBytes(await shader.ReadToEndAsync(stop)),
                        stop);
                }

                break;
            case "/Pad.bin" or "/Label.bin":
                // Decompress here, because not all browsers accept Brotli over HTTP, and the connection is local
                // anyway.
                await stream.WriteAsync(Head("200 OK", "application/octet-stream", null), stop);
                await using (var unpacked = new BrotliStream(Resource(path[1..]), CompressionMode.Decompress))
                {
                    await unpacked.CopyToAsync(stream, 1 << 18, stop);
                }

                break;
            case "/live" when r.Headers.GetValueOrDefault(
                "Upgrade")?.Equals("websocket", StringComparison.OrdinalIgnoreCase) == true
                && r.Headers.TryGetValue("Sec-WebSocket-Key", out var key):
                await stream.WriteAsync(
                    Encoding.ASCII.GetBytes(
                        "HTTP/1.1 101 Switching Protocols\r\n"
                        + "Upgrade: websocket\r\n"
                        + "Connection: Upgrade\r\n"
                        + $"Sec-WebSocket-Accept: {AcceptKey(key)}\r\n\r\n"),
                    stop);
                using (var web = WebSocket.CreateFromStream(
                    stream,
                    new WebSocketCreationOptions { IsServer = true, KeepAliveInterval = TimeSpan.FromSeconds(20) }))
                {
                    await Show(web, GetAspect(query), stop);
                }

                break;
            default:
                await Send(stream, "404 Not Found", "text/plain", "Not found"u8.ToArray(), stop);
                break;
        }
    }

    private static Stream Resource(string name) => typeof(OverlayServer).Assembly.GetManifestResourceStream(name)!;

    private static byte[] Head(string status, string type, int? length) => Encoding.ASCII.GetBytes(
        $"HTTP/1.1 {status}\r\n"
        + $"Content-Type: {type}\r\n"
        + (length is { } n ? $"Content-Length: {n}\r\n" : "")
        + "Cache-Control: no-store\r\n"
        + "X-Content-Type-Options: nosniff\r\n"
        + "Cross-Origin-Resource-Policy: same-origin\r\n"
        + "Connection: close\r\n\r\n");

    private static async Task Send(Stream stream, string status, string type, byte[] body, CancellationToken stop)
    {
        await stream.WriteAsync(Head(status, type, body.Length), stop);
        await stream.WriteAsync(body, stop);
    }

    /// <summary>Sec-WebSocket-Accept value, see RFC 6455.</summary>
    public static string AcceptKey(string key) =>
        Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));

    private static float GetAspect(string query)
    {
        const string name = "aspect=";
        var text = query.Split('&').FirstOrDefault(p => p.StartsWith(name, StringComparison.Ordinal))?[name.Length..];
        return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var a) && a is > 0.1f and < 10
            ? a
            : 4 / 3f;
    }

    private async Task Show(WebSocket web, float aspect, CancellationToken stop)
    {
        using var gone = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var closed = WaitForClose(web, gone);
        Interlocked.Increment(ref _viewers);
        Changed?.Invoke();

        // Paced by the controller's reports, because Windows timers are too coarse for 60 frames per second.
        using var fresh = new SemaphoreSlim(0, 1);
        using var scene = new OverlayScene(settings, pad, () => Signal(fresh));

        try
        {
            var nextCheck = 0L;
            var last = 0L;

            while (true)
            {
                await fresh.WaitAsync(scene.IsEmpty ? CheckMs : SilentMs, gone.Token);
                var since = Stopwatch.GetElapsedTime(last);
                if (since.TotalMilliseconds < FrameMs) continue;

                last = Stopwatch.GetTimestamp();
                if (Environment.TickCount64 >= nextCheck)
                {
                    nextCheck = Environment.TickCount64 + CheckMs;
                    scene.FollowSettings();

                    // An empty message clears the page.
                    if (scene.FollowPad() && scene.IsEmpty)
                    {
                        await Send(ReadOnlyMemory<byte>.Empty);
                    }
                }

                // Waits for the client, so that a slow one gets fewer frames instead of outdated ones.
                if (scene.Step((float)Math.Min(since.TotalSeconds, 0.1)))
                {
                    await Send(scene.Pack(aspect)).WaitAsync(Patience, gone.Token);
                }
            }
        }
        finally
        {
            Interlocked.Decrement(ref _viewers);
            Changed?.Invoke();
            gone.Cancel();
            await closed;
        }

        Task Send(ReadOnlyMemory<byte> picture) =>
            web.SendAsync(picture, WebSocketMessageType.Binary, true, gone.Token).AsTask();
    }

    private static void Signal(SemaphoreSlim fresh)
    {
        try
        {
            if (fresh.CurrentCount == 0)
            {
                fresh.Release();
            }
        }
        catch (Exception ex) when (ex is SemaphoreFullException or ObjectDisposedException)
        {
            // Already closed, or the page has just disconnected.
        }
    }

    // The page never sends data, but a closed connection is only detected by reading.
    private static async Task WaitForClose(WebSocket web, CancellationTokenSource gone)
    {
        var buffer = new byte[256];
        try
        {
            while ((await web.ReceiveAsync(buffer.AsMemory(), gone.Token)).MessageType != WebSocketMessageType.Close)
            {
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or IOException
            or ObjectDisposedException)
        {
            // Closed without a close frame.
        }

        await gone.CancelAsync();
    }
}
