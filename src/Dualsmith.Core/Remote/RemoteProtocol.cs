// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Dualsmith.Core.Audio;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.History;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;

namespace Dualsmith.Core.Remote;

// The phone controls the PC app over the local network. It uses one TLS connection with messages consisting of four
// bytes of length, one byte of type, and JSON or the live state of the controller.
// The PC sends Hello first. The phone answers with its key or, for pairing, with a proof that it knows the code.
// Hello, Login and LoginAnswer must stay compatible with all versions, so that the user can be told what to update.
// Fields may be added, but never renamed or removed.

public enum RemoteError { None, WrongCode, UnknownPhone, OtherVersion }

/// <param name="Pairing">The PC is currently displaying a pairing code.</param>
public sealed record Hello(int Version, string Name, byte[] Nonce, bool Pairing);

/// <param name="Token">Key received during pairing.</param>
/// <param name="Nonce">Used with <paramref name="Proof"/> instead of a key during pairing.</param>
public sealed record Login(int Version, string PhoneId, string PhoneName, byte[]? Token, byte[]? Nonce, byte[]? Proof);

/// <param name="Token">New key for a newly paired phone.</param>
/// <param name="Proof">Proof that the PC knows the code.</param>
public sealed record LoginAnswer(RemoteError Error, byte[]? Token = null, byte[]? Proof = null);

/// <summary>Controller settings. Messages only contain the groups that have changed.</summary>
public sealed class RemoteProfile
{
    public LightingSettings? Lighting { get; set; }
    public ChargingSettings? Charging { get; set; }
    public AudioSettings? Audio { get; set; }
    public TrackpadSettings? Trackpad { get; set; }
    public EmulationSettings? Emulation { get; set; }
    public SoftwareCalibration? Calibration { get; set; }
    public ShortcutSettings? Shortcuts { get; set; }
}

/// <param name="LowAt">Low battery threshold in percent.</param>
public sealed record RemoteBattery(int Percent, ChargingState Charging, int LowAt);

/// <param name="Id">Stable id that does not reveal the address of the controller.</param>
/// <param name="Skin">Id of the skin, or "auto".</param>
/// <param name="Battery">Null if not known yet.</param>
public sealed record RemotePad(
    string Id,
    string Name,
    bool IsEdge,
    bool IsBluetooth,
    bool HasPairedLeds,
    string BodyColor,
    string Skin,
    RemoteBattery? Battery = null);

/// <summary>Controller state other than the input.</summary>
/// <param name="Game">Id of the active profile, empty for the default settings.</param>
/// <param name="HasXboxSeries">The PC can emulate an Xbox Series controller.</param>
public sealed record RemoteState(
    EmulationTarget Emulation = EmulationTarget.None,
    string EmulationError = "",
    bool CanHide = false,
    LightSource Light = LightSource.Usual,
    LightPreview Preview = LightPreview.None,
    bool MicMuted = false,
    string Game = "",
    TestTone Tone = TestTone.Off,
    LinkQuality Link = LinkQuality.None,
    bool HasXboxSeries = false);

/// <summary>A profile that can be activated.</summary>
/// <param name="Programs">Display names of the games that activate it.</param>
public sealed record RemoteGame(string Id, string Name, string Programs = "");

/// <summary>Additional data the PC sends for the current page.</summary>
public enum RemoteTopic { None, Sticks, Gyro, Health, Overlay }

/// <summary>Motor and trigger test. The motors stop automatically after a short time.</summary>
/// <param name="Left">Motor strength, 0-255.</param>
/// <param name="Resistance">Both triggers have resistance from the middle of their travel.</param>
public sealed record RemoteTest(byte Left, byte Right, bool Resistance);

public enum GyroAction { Start, Cancel, Reset, Automatic, ByHand }

/// <summary>Gyroscope and calibration data.</summary>
/// <param name="Progress">Progress of the measurement, 0..1.</param>
/// <param name="At">Time of the calibration, null = never.</param>
/// <param name="Before">Angular rate at rest without correction, in degrees per second, null = unknown.</param>
/// <param name="After">Same with correction.</param>
public sealed record RemoteGyro(
    GyroMeasuring State, double Progress, bool Automatic, DateTime? At, double? Before, double? After);

/// <summary>Battery and stick statistics.</summary>
/// <param name="Use">What is currently using the battery.</param>
/// <param name="Firmware">Firmware version, empty if unknown.</param>
public sealed record RemoteHealth(PadHistory History, BatteryUse Use, string Firmware)
{
    /// <summary>
    /// Changes only when there is something new to show. The history itself updates its time every second.
    /// </summary>
    [JsonIgnore]
    public (object?, object?, object?) Mark =>
        (History.Battery, History.Sticks, (Use, Firmware, History.Now?.Percent, (int)(History.Now?.Minutes ?? 0)));
}

/// <summary>Connection history for the chart.</summary>
/// <param name="IsWhole">Complete history instead of only new entries.</param>
public sealed record RemoteLink(bool IsWhole, LinkPoint[] Parts);

/// <summary>Raw usage counters, see <see cref="UsageStats"/>.</summary>
/// <param name="Block">
/// Raw data, parsed on the phone because of the localised names. Empty if the controller did not respond.
/// </param>
public sealed record RemoteUsage(byte[] Block, int Firmware);

/// <summary>Settings and state of the OBS overlay.</summary>
/// <param name="Viewers">Number of connected viewers.</param>
public sealed record RemoteOverlay(
    OverlaySettings Settings, string Address, int Viewers, RemoteServerState State, string Error);

/// <summary>Skins of the model. Stored on the PC and shared by all phones.</summary>
/// <param name="Skin">Id of the skin selected for this controller, or "auto".</param>
/// <param name="Own">Custom skins, shared by all controllers.</param>
public sealed record RemotePaint(string Skin, PadSkin[] Own)
{
    public bool IsSame(RemotePaint? other) => other != null && Skin == other.Skin && Own.SequenceEqual(other.Own);
}

public enum ProfileChange { Add, Rename, Copy, Remove }

/// <param name="Id">Profile id, empty for the default settings. Ignored for new profiles.</param>
/// <param name="Name">Name for a new or renamed profile. May be empty for a new one.</param>
public sealed record ProfileEdit(ProfileChange Change, string Id = "", string Name = "");

public enum RemotePower { Off, Restart }

/// <summary>State of the remote server or the overlay server.</summary>
public enum RemoteServerState { Off, Listening, PortIsTaken, Failed }

public sealed class FromPhone
{
    /// <summary>Sequence number of the edits.</summary>
    public long Number { get; set; }
    public RemoteProfile? Edit { get; set; }
    /// <summary>Target controller of the edit, as the PC may have switched meanwhile.</summary>
    public string? EditOf { get; set; }
    /// <summary>Target profile of the edit, for the same reason.</summary>
    public string EditGame { get; set; } = "";
    /// <summary>Activates this profile, empty for the default settings.</summary>
    public string? Game { get; set; }
    /// <summary>Selects another controller.</summary>
    public string? Pad { get; set; }
    public EmulationTarget? Emulation { get; set; }
    public LightPreview? Preview { get; set; }
    public bool Identify { get; set; }
    public bool ResetLight { get; set; }
    /// <summary>Whether the 3D model is visible and needs frequent updates.</summary>
    public bool? Watch { get; set; }
    public RemoteTopic? Topic { get; set; }
    /// <summary>The app is in the background and only needs battery updates.</summary>
    public bool? Rest { get; set; }
    public RemoteTest? Test { get; set; }
    public TestTone? Tone { get; set; }
    /// <summary>Stops running tests, sounds and the gyroscope calibration.</summary>
    public bool Quiet { get; set; }
    public GyroAction? Gyro { get; set; }
    public ProfileEdit? Profiles { get; set; }
    public RemotePower? Power { get; set; }
    /// <summary>Requests the usage counters, which takes a moment.</summary>
    public bool ReadUsage { get; set; }
    /// <summary>Like <see cref="Edit"/>, but not tied to a controller.</summary>
    public OverlaySettings? Overlay { get; set; }
    /// <inheritdoc cref="Overlay"/>
    public RemotePaint? Paint { get; set; }
}

public sealed class FromPc
{
    /// <summary>Last edit included in <see cref="Profile"/>.</summary>
    public long Done { get; set; }
    public RemotePad[]? Pads { get; set; }
    /// <summary>Controller this message is about, empty if there is none.</summary>
    public string? Pad { get; set; }
    public RemoteState? State { get; set; }
    public RemoteGame[]? Games { get; set; }
    public RemoteProfile? Profile { get; set; }
    public RemoteGyro? Gyro { get; set; }
    public RemoteHealth? Health { get; set; }
    public RemoteUsage? Usage { get; set; }
    public RemoteLink? Link { get; set; }
    public RemoteOverlay? Overlay { get; set; }
    public RemotePaint? Paint { get; set; }
}

/// <summary>Response to a discovery request.</summary>
public sealed record FoundPc(string Name, int Port, string Id);

/// <summary>A paired PC.</summary>
public sealed record KnownPc(string Name, string Address, int Port, string Fingerprint, byte[] Token);

[JsonSourceGenerationOptions(
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(Hello))]
[JsonSerializable(typeof(Login))]
[JsonSerializable(typeof(LoginAnswer))]
[JsonSerializable(typeof(FromPhone))]
[JsonSerializable(typeof(FromPc))]
[JsonSerializable(typeof(FoundPc))]
[JsonSerializable(typeof(KnownPc))]
internal sealed partial class RemoteJson : JsonSerializerContext;

public static class RemoteProtocol
{
    /// <summary>
    /// Protocol version. Whole settings groups are exchanged, so an older app would drop what it does not know. On a
    /// mismatch the phone says which side needs the update. Set in Directory.Build.props and raised by a release if the
    /// messages have changed.
    /// </summary>
    public const int Version = Versions.Protocol;

    /// <summary>UDP port for discovery, and the default TCP port.</summary>
    public const int Port = 47620;

    /// <summary>Keep-alive interval, so the phone notices a lost connection.</summary>
    public static readonly TimeSpan
        KeepAlive = TimeSpan.FromSeconds(2),
        Lost = TimeSpan.FromSeconds(8),
        LoginTime = TimeSpan.FromSeconds(15);

    /// <summary>Keep-alive interval while the phone app is in the background, to save battery.</summary>
    public static readonly TimeSpan
        RestingKeepAlive = TimeSpan.FromSeconds(45),
        RestingLost = TimeSpan.FromSeconds(150);

    /// <summary>Accepts private addresses only, as a PC can also have a public one.</summary>
    public static bool IsLocal(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address)) return true;

        if (address.AddressFamily != AddressFamily.InterNetwork)
        {
            return address.IsIPv6LinkLocal || address.IsIPv6UniqueLocal;
        }

        // Private ranges of RFC 1918, and link-local addresses.
        var b = address.GetAddressBytes();
        return b[0] == 10
            || (b[0] == 172 && b[1] is >= 16 and <= 31)
            || (b[0] == 192 && b[1] == 168)
            || (b[0] == 169 && b[1] == 254);
    }

    /// <summary>Whether both addresses are in the same subnet.</summary>
    public static bool IsSameNetwork(IPAddress one, IPAddress other, IPAddress mask)
    {
        var (a, b, m) = (one.GetAddressBytes(), other.GetAddressBytes(), mask.GetAddressBytes());
        return a.Length == b.Length && a.Length == m.Length && !m.Where((bits, i) => ((a[i] ^ b[i]) & bits) != 0).Any();
    }

    public static byte[] Fingerprint(X509Certificate certificate) => SHA256.HashData(certificate.GetRawCertData());
}

/// <summary>
/// Message framing over a stream, which is encrypted for phones. Reads and writes may run in parallel, writes are
/// serialised.
/// </summary>
public sealed class RemoteChannel(Stream stream) : IDisposable
{
    /// <summary>Message types. Track carries a <see cref="StickTrack"/>.</summary>
    public const byte Json = 1, Live = 2, Track = 3;
    private const int LongestMessage = 256 * 1024, LongestGreeting = 8 * 1024;
    // Message length and type.
    private const int HeaderLength = 5;

    private readonly SemaphoreSlim _writing = new(1, 1);
    private readonly byte[] _header = new byte[HeaderLength];

    /// <summary>Certificate fingerprint of the other side, used by the phone.</summary>
    public byte[] PeerFingerprint => RemoteProtocol.Fingerprint(((SslStream)stream).RemoteCertificate!);

    public Task Send<T>(T message, JsonTypeInfo<T> type, CancellationToken stop) =>
        Send(Json, JsonSerializer.SerializeToUtf8Bytes(message, type), stop);

    public async Task Send(byte kind, ReadOnlyMemory<byte> payload, CancellationToken stop)
    {
        var frame = new byte[HeaderLength + payload.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, payload.Length);
        frame[4] = kind;
        payload.CopyTo(frame.AsMemory(HeaderLength));
        await _writing.WaitAsync(stop);

        try
        {
            await stream.WriteAsync(frame, stop);
        }
        finally
        {
            _writing.Release();
        }
    }

    public async Task<(byte Kind, byte[] Payload)> Read(CancellationToken stop, int longest = LongestMessage)
    {
        await stream.ReadExactlyAsync(_header, stop);
        var length = BinaryPrimitives.ReadInt32LittleEndian(_header);
        if (length < 0 || length > longest) throw new InvalidDataException();

        var payload = new byte[length];
        await stream.ReadExactlyAsync(payload, stop);
        return (_header[4], payload);
    }

    /// <summary>Used during the handshake, before the other side is authenticated.</summary>
    public async Task<T> Read<T>(JsonTypeInfo<T> type, CancellationToken stop) where T : class
    {
        var (kind, payload) = await Read(stop, LongestGreeting);
        return kind == Json
            ? JsonSerializer.Deserialize(payload, type) ?? throw new InvalidDataException()
            : throw new InvalidDataException();
    }

    public void Dispose() => stream.Dispose();
}
