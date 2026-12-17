// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Channels;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Remote;

/// <summary>The PC rejected the phone. Retrying does not help.</summary>
public sealed class RemoteRefused(RemoteError error, int pcVersion = RemoteProtocol.Version)
    : Exception(error.ToString())
{
    public RemoteError Error => error;

    /// <summary>
    /// For <see cref="RemoteError.OtherVersion"/>: true if the PC needs the update, false if it is the phone.
    /// </summary>
    public bool IsPcOlder => pcVersion < RemoteProtocol.Version;
}

/// <summary>
/// Phone side of the connection. <see cref="Profile"/> is a local copy of the settings that view models can edit in
/// place. Designed for a single UI thread: messages are applied when it calls <see cref="Update"/>, except for the live
/// state.
/// </summary>
public sealed class RemoteClient : IDisposable
{
    private const int EditPauseMs = 40;

    private readonly RemoteChannel _channel;
    private readonly CancellationTokenSource _stop = new();
    private readonly Channel<FromPhone> _out = Channel.CreateUnbounded<FromPhone>(new() { SingleReader = true });
    private readonly Channel<FromPc> _in = Channel.CreateUnbounded<FromPc>(new() { SingleWriter = true });
    private readonly HashSet<string> _edited = [];
    private readonly Dictionary<string, long> _sent = [];
    private long _number, _nextEdit;
    private RemoteTopic _topic;
    private volatile bool _rests;
    private long _heard;

    /// <summary>With the current address and name, for saving.</summary>
    public KnownPc Pc { get; }

    public IReadOnlyList<RemotePad> Pads { get; private set; } = [];

    /// <summary>The controller list has arrived, so an empty one means that none is connected.</summary>
    public bool KnowsPads { get; private set; }

    public RemotePad? Pad { get; private set; }
    public RemoteState State { get; private set; } = new();

    /// <summary>Profiles of <see cref="Pad"/> besides the default settings.</summary>
    public IReadOnlyList<RemoteGame> Games { get; private set; } = [];

    /// <summary>The instance stays the same as long as <see cref="Pad"/> does.</summary>
    public DeviceProfile Profile { get; private set; } = new();

    /// <summary>The settings of <see cref="Pad"/> have arrived.</summary>
    public bool IsReady { get; private set; }

    /// <summary>Only available while its topic is followed, see <see cref="Follow"/>.</summary>
    public RemoteGyro? Gyro { get; private set; }

    /// <inheritdoc cref="Gyro"/>
    public RemoteHealth? Health { get; private set; }

    /// <inheritdoc cref="Gyro"/>
    public RemoteUsage? Usage { get; private set; }

    /// <summary>Copy of the history on the PC, empty until the topic Sticks is followed.</summary>
    public LinkHistory Link { get; private set; } = new();

    /// <inheritdoc cref="Gyro"/>
    public RemoteOverlay? Overlay { get; private set; }

    /// <summary>Local copy, always the same instance. Call <see cref="EditOverlay"/> after changing it.</summary>
    public OverlaySettings OverlaySettings { get; } = new();

    /// <summary>
    /// Skins from the PC, always the same instance. Only the skin of <see cref="Pad"/> and the custom ones are used.
    /// Call <see cref="EditPaint"/> after changing them.
    /// </summary>
    public AppSettings Colors { get; } = new();

    /// <summary>The skins of the PC have arrived.</summary>
    public bool KnowsColors { get; private set; }

    /// <summary>
    /// Stick and trigger positions of every report, only for the topic Sticks. Raised on a background thread.
    /// </summary>
    public event Action<InputState>? Tracked;

    /// <summary>New data is ready for <see cref="Update"/>. Raised on a background thread.</summary>
    public event Action? Arrived;

    /// <summary>Latest state for displaying values. Use <see cref="LiveAt"/> for smooth animation.</summary>
    public LiveState? Live { get; private set; }

    private readonly LivePlayback _playback = new();

    /// <summary>Interpolated state for the current frame.</summary>
    /// <param name="now"><see cref="Stopwatch"/> time in seconds.</param>
    public LiveState? LiveAt(double now) => Live == null ? null : _playback.At(now) ?? Live;

    /// <summary>Completes when the connection is lost or closed.</summary>
    public Task Closed { get; }

    private RemoteClient(RemoteChannel channel, KnownPc pc)
    {
        _channel = channel;
        Pc = pc;
        Closed = Task.Run(Run);
    }

    private static async Task<(RemoteChannel Channel, Hello Hello)> Open(
        string address, int port, string? fingerprint, CancellationToken stop)
    {
        var tcp = new TcpClient { NoDelay = true };
        SslStream? stream = null;

        try
        {
            await tcp.ConnectAsync(address, port, stop);
            stream = new SslStream(tcp.GetStream());
            await stream.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
            {
                TargetHost = "dualsmith",
                // The certificate is self-signed. A known PC must present the same one as before, a new PC is verified
                // with the proof of the pairing code before anything is trusted.
                RemoteCertificateValidationCallback = (_, certificate, _, _) =>
                    certificate != null
                        && (fingerprint == null || Convert.ToHexString(
                            RemoteProtocol.Fingerprint(certificate)) == fingerprint),
            }, stop);
            var channel = new RemoteChannel(stream);
            var hello = await channel.Read(RemoteJson.Default.Hello, stop);

            return hello.Version == RemoteProtocol.Version
                ? (channel, hello)
                : throw new RemoteRefused(RemoteError.OtherVersion, hello.Version);
        }
        catch
        {
            stream?.Dispose();
            tcp.Dispose();
            throw;
        }
    }

    private static CancellationTokenSource CreateLoginTimeout(CancellationToken stop)
    {
        var s = CancellationTokenSource.CreateLinkedTokenSource(stop);
        s.CancelAfter(RemoteProtocol.LoginTime);
        return s;
    }

    /// <summary>Finds an address of the PC that this phone can reach, as the PC may be in several networks.</summary>
    public static async Task<string> FindReachable(string[] addresses, int port, CancellationToken stop)
    {
        if (addresses.Length == 1) return addresses[0];

        using var enough = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var tries = addresses.Select(async address =>
        {
            using var tcp = new TcpClient();
            await tcp.ConnectAsync(address, port, enough.Token);
            return address;
        }).ToList();

        try
        {
            while (tries.Count > 1)
            {
                var first = await Task.WhenAny(tries);
                if (first.IsCompletedSuccessfully) return first.Result;

                // Marks the exception as observed.
                _ = first.Exception;
                tries.Remove(first);
            }

            return await tries[0];
        }
        finally
        {
            await enough.CancelAsync();
        }
    }

    /// <summary>First connection, using the code shown on the PC.</summary>
    public static async Task<RemoteClient> Pair(
        string address, int port, string code, string phoneId, string phoneName, CancellationToken stop)
    {
        using var hurry = CreateLoginTimeout(stop);
        var (channel, hello) = await Open(address, port, null, hurry.Token);

        try
        {
            var nonce = RandomNumberGenerator.GetBytes(PairingCode.NonceLength);
            var fingerprint = channel.PeerFingerprint;
            var key = await Task.Run(() => PairingCode.Key(code, hello.Nonce, nonce), stop);
            await channel.Send(
                new Login(
                    RemoteProtocol.Version,
                    phoneId,
                    phoneName,
                    null,
                    nonce,
                    PairingCode.PhoneProof(key, fingerprint, phoneId)),
                RemoteJson.Default.Login,
                hurry.Token);
            var answer = await channel.Read(RemoteJson.Default.LoginAnswer, hurry.Token);

            if (answer.Error != RemoteError.None) throw new RemoteRefused(answer.Error);

            // An impostor could accept any code, but cannot prove that it knows it.
            if (answer is not { Token: { } token, Proof: { } proof }
                || !CryptographicOperations.FixedTimeEquals(proof, PairingCode.PcProof(key, fingerprint, token)))
            {
                throw new RemoteRefused(RemoteError.WrongCode);
            }

            return new RemoteClient(
                channel, new KnownPc(hello.Name, address, port, Convert.ToHexString(fingerprint), token));
        }
        catch
        {
            channel.Dispose();
            throw;
        }
    }

    public static async Task<RemoteClient> Connect(KnownPc pc, string phoneId, string phoneName, CancellationToken stop)
    {
        using var hurry = CreateLoginTimeout(stop);
        var (channel, hello) = await Open(pc.Address, pc.Port, pc.Fingerprint, hurry.Token);

        try
        {
            await channel.Send(
                new Login(RemoteProtocol.Version, phoneId, phoneName, pc.Token, null, null),
                RemoteJson.Default.Login,
                hurry.Token);
            var answer = await channel.Read(RemoteJson.Default.LoginAnswer, hurry.Token);
            if (answer.Error != RemoteError.None) throw new RemoteRefused(answer.Error);
            return new RemoteClient(channel, pc with { Name = hello.Name });
        }
        catch
        {
            channel.Dispose();
            throw;
        }
    }

    private async Task Run()
    {
        async Task Listen()
        {
            while (true)
            {
                var patience = _rests ? RemoteProtocol.RestingLost : RemoteProtocol.Lost;
                var (kind, payload) = await _channel.Read(_stop.Token).WaitAsync(patience, _stop.Token);
                Interlocked.Increment(ref _heard);

                if (kind == RemoteChannel.Track)
                {
                    foreach (var s in StickTrack.Read(payload))
                    {
                        Tracked?.Invoke(s);
                    }
                }
                else if (kind == RemoteChannel.Live)
                {
                    if (LiveState.Unpack(payload) is not { } live) continue;

                    Live = live;
                    _playback.Add(live, Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
                }
                else if (kind == RemoteChannel.Json
                    && JsonSerializer.Deserialize(payload, RemoteJson.Default.FromPc) is { } m)
                {
                    _in.Writer.TryWrite(m);
                    Arrived?.Invoke();
                }
            }
        }

        async Task SendLoop()
        {
            await foreach (var m in _out.Reader.ReadAllAsync(_stop.Token))
            {
                await _channel.Send(m, RemoteJson.Default.FromPhone, _stop.Token);
            }
        }

        try
        {
            await await Task.WhenAny(Listen(), SendLoop());
        }
        catch (Exception)
        {
            // Connection lost: subscribers of Closed reconnect.
        }
        finally
        {
            await _stop.CancelAsync();
            _channel.Dispose();
        }
    }

    public void Send(FromPhone message) => _out.Writer.TryWrite(message);

    public void SetWatching(bool on) => Send(new FromPhone { Watch = on });

    /// <summary>Selects what the PC sends for the current page.</summary>
    public void Follow(RemoteTopic topic)
    {
        if (topic == _topic) return;

        _topic = topic;
        (Gyro, Health, Usage, Overlay) = (null, null, null, null);
        Send(new FromPhone { Topic = topic });
    }

    /// <summary>
    /// Reduces traffic while the app is in the background. When it returns, the connection is checked, as it may be
    /// gone.
    /// </summary>
    public async void SetResting(bool on)
    {
        if (on == _rests) return;

        _rests = on;
        var heard = Interlocked.Read(ref _heard);
        Send(new FromPhone { Rest = on });
        if (on) return;

        await Task.Delay(RemoteProtocol.Lost);
        if (Interlocked.Read(ref _heard) == heard)
        {
            await _stop.CancelAsync();
        }
    }

    /// <summary>Sends the changed overlay settings, see <see cref="Edit"/>.</summary>
    public void EditOverlay()
    {
        if (Overlay != null)
        {
            _edited.Add(nameof(Overlay));
        }
    }

    /// <summary>Sends the changed skins, see <see cref="Edit"/>.</summary>
    public void EditPaint()
    {
        if (KnowsColors)
        {
            _edited.Add(nameof(RemotePaint));
        }
    }

    public void Choose(string padId)
    {
        if (padId == Pad?.Id) return;

        // The displayed settings belong to the previous one.
        IsReady = false;
        Send(new FromPhone { Pad = padId });
    }

    public Task SwitchEmulation(EmulationTarget target)
    {
        if (target != EmulationTarget.None)
        {
            Profile.Emulation.Target = target;
        }

        Send(new FromPhone { Emulation = target });
        return Task.CompletedTask;
    }

    public void SwitchGame(string id) => Send(new FromPhone { Game = id });

    /// <summary>
    /// Queues a changed settings group. It is sent with the next <see cref="Update"/>, so quick changes are combined.
    /// </summary>
    public void Edit(string group)
    {
        if (IsReady)
        {
            _edited.Add(group);
        }
    }

    [Flags]
    public enum News { None = 0, Pads = 1, Pad = 2, State = 4, Settings = 8, Topic = 16 }

    /// <summary>Applies received data and sends queued edits. Returns what is new.</summary>
    public News Update()
    {
        var news = News.None;
        while (_in.Reader.TryRead(out var m))
        {
            news |= Apply(m);
        }

        var now = Environment.TickCount64;
        if (_edited.Count == 0 || now < _nextEdit) return news;

        _nextEdit = now + EditPauseMs;
        _number++;

        foreach (var group in _edited)
        {
            _sent[group] = _number;
        }

        // Clone through JSON, because the original may change before the other thread serialises it.
        var overlay = _edited.Contains(nameof(Overlay)) ? SettingsCopy.CreateCopy(OverlaySettings) : null;
        var paint = _edited.Contains(nameof(RemotePaint))
            ? new RemotePaint(Colors.PadSkin, [.. Colors.OwnSkins])
            : null;
        var others = (overlay != null ? 1 : 0) + (paint != null ? 1 : 0);
        var edit = SettingsCopy.CreateCopy(Profile).Only(_edited.Contains);
        Send(new FromPhone
        {
            Number = _number,
            EditOf = Pad?.Id,
            EditGame = State.Game,
            Overlay = overlay,
            Paint = paint,
            Edit = _edited.Count == others
                ? null
                : JsonSerializer.Deserialize(
                    JsonSerializer.SerializeToUtf8Bytes(edit, RemoteJson.Default.RemoteProfile),
                    RemoteJson.Default.RemoteProfile)
        });
        _edited.Clear();

        return news;
    }

    private News Apply(FromPc m)
    {
        var news = News.None;
        if (m.Pads is { } pads)
        {
            news |= ApplyPads(pads);
        }

        if (m.Pad is { } id)
        {
            SwitchTo(id);
            news |= News.Pad;
        }

        if (m.Gyro is { } gyro)
        {
            Gyro = gyro;
            news |= News.Topic;
        }

        if (m.Health is { } health)
        {
            Health = health;
            news |= News.Topic;
        }

        if (m.Usage is { } usage)
        {
            Usage = usage;
            news |= News.Topic;
        }

        if (m.Link is { } link)
        {
            if (link.IsWhole)
            {
                Link = new();
            }

            Link.Add(link.Parts);
        }

        if (m.Overlay is { } overlay && IsOlder(nameof(Overlay)))
        {
            Overlay = overlay;
            SettingsCopy.CopyTo(overlay.Settings, OverlaySettings);
            news |= News.Topic;
        }

        if (m.Paint is { } paint && IsOlder(nameof(RemotePaint)))
        {
            (Colors.PadSkin, Colors.OwnSkins) = (paint.Skin, [.. paint.Own]);
            KnowsColors = true;
            news |= News.State;
        }

        if (m.State is { } state)
        {
            State = state;
            news |= News.State;
        }

        if (m.Games is { } games)
        {
            Games = games;
            news |= News.State;
        }

        if (m.Profile is not { } profile) return news;

        profile.Only(IsOlder).CopyTo(Profile);
        IsReady = true;
        return news | News.Settings;

        // A pending local change is newer than the state from the PC.
        bool IsOlder(string group) => !_edited.Contains(group) && _sent.GetValueOrDefault(group) <= m.Done;
    }

    private News ApplyPads(RemotePad[] pads)
    {
        // Battery level and body colour alone do not require an update of the page.
        static IEnumerable<RemotePad> Plain(IEnumerable<RemotePad> pads) =>
            pads.Select(p => p with { Battery = null, Skin = "" });

        var isSame = KnowsPads && Plain(pads).SequenceEqual(Plain(Pads));
        Pads = pads;
        KnowsPads = true;

        if (Pad != null)
        {
            Pad = pads.FirstOrDefault(p => p.Id == Pad.Id) ?? Pad;
        }

        return isSame ? News.State : News.Pads;
    }

    // Clears the state of the previous controller.
    private void SwitchTo(string id)
    {
        Pad = Pads.FirstOrDefault(p => p.Id == id);
        Profile = new();
        State = new();
        Games = [];
        IsReady = false;
        // Contains the orientation of the previous one.
        Live = null;
        Gyro = null;
        Health = null;
        Usage = null;
        Link = new();
        _playback.Clear();
        _edited.Clear();
        _sent.Clear();
    }

    public void Dispose() => _stop.Cancel();
}
