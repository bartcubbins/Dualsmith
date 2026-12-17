// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Remote;

/// <summary>
/// PC side of the remote control. Connections are encrypted with a self-signed certificate. A phone needs a key, which
/// it receives once in exchange for the pairing code.
/// </summary>
/// <param name="port">Overrides the settings, only used in tests.</param>
/// <param name="version">Only set in tests.</param>
public sealed class RemoteServer(
    IRemoteHost host,
    RemoteSettings settings,
    Action save,
    string certificateFile,
    int? port = null,
    int version = RemoteProtocol.Version)
    : IRemoteServer
{
    private const int MaxUnauthenticated = 6, MaxPhones = 8, MaxWrongCodes = 5;
    private static readonly TimeSpan CodeLife = TimeSpan.FromMinutes(3);

    private sealed record Pairing(string Code, long Until)
    {
        public int Wrong;
    }

    private readonly object _lock = new();
    // Session -> phone id.
    private readonly Dictionary<object, string> _connected = [];
    private readonly Dictionary<object, CancellationTokenSource> _sessions = [];
    private CancellationTokenSource? _stop;
    private Socket? _tcp, _udp;
    private X509Certificate2? _certificate;
    private byte[] _fingerprint = [];
    private Pairing? _pairing;
    private int _strangers;

    public RemoteServerState State { get; private set; }
    public string Error { get; private set; } = "";
    public int ActualPort { get; private set; }

    /// <summary>Raised on a background thread when the settings page has to refresh.</summary>
    public event Action? Changed;

    /// <summary>A phone changed the settings of this controller. Raised on a background thread.</summary>
    public event Action<IRemotePad>? Edited;

    public bool IsConnected(string phoneId)
    {
        lock (_lock)
        {
            return _connected.ContainsValue(phoneId);
        }
    }

    public (string Id, string Name)[] Connected
    {
        get
        {
            lock (_lock)
            {
                return settings.Phones
                    .Where(p => _connected.ContainsValue(p.Id))
                    .Select(p => (p.Id, p.Name))
                    .ToArray();
            }
        }
    }

    public string? ShownCode => _pairing is { } p && Environment.TickCount64 < p.Until ? p.Code : null;

    public void Start()
    {
        lock (_lock)
        {
            if (_stop != null) return;

            var tcp = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                _certificate ??= LoadCertificate(certificateFile);
                _fingerprint = RemoteProtocol.Fingerprint(_certificate);
                tcp.Bind(new IPEndPoint(IPAddress.Any, port ?? settings.Port));
                tcp.Listen(8);
                ActualPort = ((IPEndPoint)tcp.LocalEndPoint!).Port;
                _tcp = tcp;
                _udp = OpenSearch();
                _stop = new CancellationTokenSource();

                var stop = _stop.Token;
                Task.Run(() => Accept(tcp, stop), CancellationToken.None);

                if (_udp is { } udp)
                {
                    Task.Run(() => AnswerSearch(udp, stop), CancellationToken.None);
                }

                State = RemoteServerState.Listening;
                Error = "";
            }
            catch (Exception ex)
            {
                tcp.Dispose();
                var why = (ex as SocketException)?.SocketErrorCode;
                State = why is SocketError.AddressAlreadyInUse or SocketError.AccessDenied
                    ? RemoteServerState.PortIsTaken
                    : RemoteServerState.Failed;
                Error = ex.Message;
                Journal.Note($"The server for phones did not start: {ex.Message}");
            }
        }

        Changed?.Invoke();
    }

    /// <summary>UDP port for discovery.</summary>
    public int SearchPort { get; private set; }

    // Discovery always uses the same port, and the reply contains the configured one. Returns null if the port is in
    // use. Connecting with the QR code or the address still works then.
    private Socket? OpenSearch()
    {
        var udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            udp.Bind(new IPEndPoint(IPAddress.Any, port == 0 ? 0 : RemoteProtocol.Port));
            SearchPort = ((IPEndPoint)udp.LocalEndPoint!).Port;
            return udp;
        }
        catch (SocketException ex)
        {
            udp.Dispose();
            Journal.Note($"Phones cannot find this PC by themselves: {ex.Message}");
            return null;
        }
    }

    public void Stop()
    {
        CancellationTokenSource? stop;
        lock (_lock)
        {
            stop = _stop;
            _stop = null;
            _pairing = null;
            State = RemoteServerState.Off;
        }

        stop?.Cancel();
        // Releases the port immediately.
        _tcp?.Dispose();
        _udp?.Dispose();
        Changed?.Invoke();
    }

    public void Dispose()
    {
        Stop();
        // Windows keeps the private key in a file until then.
        _certificate?.Dispose();
        _certificate = null;
    }

    private async Task AnswerSearch(Socket socket, CancellationToken stop)
    {
        using (socket)
        {
            try
            {
                await RemoteSearch.Answer(
                    socket, () => new FoundPc(host.Name, ActualPort, Convert.ToHexString(_fingerprint, 0, 8)), stop);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
            {
                // Stopped.
            }
        }
    }

    private static X509Certificate2 LoadCertificate(string file)
    {
        // SslStream on Windows does not support ephemeral keys, so reload the certificate from its PFX.
        if (File.Exists(file))
        {
            try
            {
                var known = X509CertificateLoader.LoadPkcs12FromFile(file, null);
                if (known.HasPrivateKey) return known;
                known.Dispose();
            }
            catch (CryptographicException)
            {
                // Corrupted: create a new one, the phones have to be paired again.
            }
        }

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=Dualsmith", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        using var made = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(30));
        var data = made.Export(X509ContentType.Pkcs12);

        File.WriteAllBytes(file, data);
        return X509CertificateLoader.LoadPkcs12(data, null);
    }

    /// <summary>Creates a new pairing code. The previous one becomes invalid.</summary>
    public string StartPairing()
    {
        var p = new Pairing(PairingCode.Create(), Environment.TickCount64 + (long)CodeLife.TotalMilliseconds);
        _pairing = p;
        return p.Code;
    }

    void IRemoteServer.StartPairing() => StartPairing();

    public void StopPairing() => _pairing = null;

    public void RemovePhone(string phoneId)
    {
        lock (_lock)
        {
            settings.Phones = [.. settings.Phones.Where(p => p.Id != phoneId)];
            foreach (var c in _connected.Where(c => c.Value == phoneId))
            {
                _sessions[c.Key].CancelAsync();
            }
        }

        save();
        Changed?.Invoke();
    }

    private async Task Accept(Socket listener, CancellationToken stop)
    {
        using (listener)
        {
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    var socket = await listener.AcceptAsync(stop);
                    if (socket.RemoteEndPoint is not IPEndPoint from
                        || !RemoteProtocol.IsLocal(from.Address)
                        || Volatile.Read(ref _strangers) >= MaxUnauthenticated)
                    {
                        socket.Dispose();
                        continue;
                    }

                    // Checked here instead of in the task, to avoid a race between simultaneous connections.
                    Interlocked.Increment(ref _strangers);
                    _ = Task.Run(() => Serve(socket, stop), CancellationToken.None);
                }
                catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
                {
                    return;
                }
                catch (SocketException)
                {
                    // Already disconnected.
                }
            }
        }
    }

    private async Task Serve(Socket socket, CancellationToken stop)
    {
        using var session = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var me = new object();
        var isStranger = true;

        void MarkAuthenticated()
        {
            if (!isStranger) return;

            isStranger = false;
            Interlocked.Decrement(ref _strangers);
        }

        try
        {
            socket.NoDelay = true;
            using var stream = new SslStream(new NetworkStream(socket, true));
            using var channel = new RemoteChannel(stream);
            if (await Authenticate(stream, channel, stop) is not { } phone) return;

            MarkAuthenticated();

            lock (_lock)
            {
                if (_connected.Count >= MaxPhones || settings.Phones.All(p => p.Id != phone))
                {
                    return;
                }

                _connected[me] = phone;
                _sessions[me] = session;
            }

            Journal.Note("A phone has connected");
            Changed?.Invoke();
            await new RemoteSession(host, channel, pad => Edited?.Invoke(pad)).Run(session.Token);
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException
            or AuthenticationException
                or InvalidDataException or JsonException or ObjectDisposedException)
        {
            Debug.WriteLine($"Remote: {ex.Message}");
        }
        finally
        {
            MarkAuthenticated();
            socket.Dispose();
            bool was;

            lock (_lock)
            {
                was = _connected.Remove(me);
                _sessions.Remove(me);
            }

            if (was)
            {
                Journal.Note("A phone has disconnected");
                Changed?.Invoke();
            }
        }
    }

    // Performs the TLS handshake and the authentication, with a timeout.
    private async Task<string?> Authenticate(SslStream stream, RemoteChannel channel, CancellationToken stop)
    {
        using var hurry = CancellationTokenSource.CreateLinkedTokenSource(stop);
        hurry.CancelAfter(RemoteProtocol.LoginTime);
        await stream.AuthenticateAsServerAsync(
            new SslServerAuthenticationOptions
            {
                ServerCertificate = _certificate,
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
            },
            hurry.Token);

        return await LogIn(channel, hurry.Token);
    }

    // Returns the id of the authenticated phone.
    private async Task<string?> LogIn(RemoteChannel channel, CancellationToken stop)
    {
        var nonce = RandomNumberGenerator.GetBytes(PairingCode.NonceLength);
        await channel.Send(
            new Hello(version, host.Name, nonce, ShownCode != null), RemoteJson.Default.Hello, stop);
        var login = await channel.Read(RemoteJson.Default.Login, stop);

        Task Say(LoginAnswer answer) => channel.Send(answer, RemoteJson.Default.LoginAnswer, stop);

        if (login.Version != version)
        {
            await Say(new(RemoteError.OtherVersion));
            return null;
        }

        if (login.PhoneId is not { Length: > 0 and <= 64 } id) return null;

        if (login.Token is { } token)
        {
            var known = IsPaired(id, token);
            await Say(new(known ? RemoteError.None : RemoteError.UnknownPhone));
            return known ? id : null;
        }

        var pairing = _pairing;
        if (ShownCode == null
            || pairing == null
            || login is not { Nonce.Length: PairingCode.NonceLength, Proof: { } proof })
        {
            await Say(new(RemoteError.WrongCode));
            return null;
        }

        var key = PairingCode.Key(pairing.Code, nonce, login.Nonce);
        if (!CryptographicOperations.FixedTimeEquals(PairingCode.PhoneProof(key, _fingerprint, id), proof))
        {
            if (Interlocked.Increment(ref pairing.Wrong) >= MaxWrongCodes)
            {
                Interlocked.CompareExchange(ref _pairing, null, pairing);
            }

            Changed?.Invoke();
            await Say(new(RemoteError.WrongCode));
            return null;
        }

        // A code is valid for one phone only, even if two connect at the same moment.
        if (Interlocked.CompareExchange(ref _pairing, null, pairing) != pairing)
        {
            await Say(new(RemoteError.WrongCode));
            return null;
        }

        var made = RandomNumberGenerator.GetBytes(32);
        Remember(id, login.PhoneName, made);
        await Say(new(RemoteError.None, made, PairingCode.PcProof(key, _fingerprint, made)));

        return id;
    }

    private bool IsPaired(string id, byte[] token)
    {
        var hash = SHA256.HashData(token);
        lock (_lock)
        {
            return settings.Phones.Any(p => p.Id == id && CryptographicOperations.FixedTimeEquals(p.KeyHash, hash));
        }
    }

    private void Remember(string id, string? phoneName, byte[] token)
    {
        var name = new string([.. (phoneName ?? "").Where(c => !char.IsControl(c)).Take(60)]);
        var phone = new RemotePhone { Id = id, Name = name, KeyHash = SHA256.HashData(token) };

        lock (_lock)
        {
            settings.Phones = [.. settings.Phones.Where(p => p.Id != id), phone];
        }

        save();
    }
}
