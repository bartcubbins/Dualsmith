// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.History;
using Dualsmith.Core.Remote;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;

namespace Dualsmith.Core.Background;

// Protocol between the background process and the window process, see LinkPlace for the transport. Uses the same
// framing as the phone protocol. Both sides have the same version, since they are installed together. Hello detects
// an old process that is still running after an update.

/// <summary>Properties of <see cref="Hid.IHidDevice"/> for the other process.</summary>
/// <param name="Number">Never reused, so that late messages cannot reach another controller.</param>
/// <param name="Past">Connection history so far, for the chart in the tester.</param>
public sealed record LinkedPad(
    int Number,
    string Path,
    string InstanceId,
    Guid? Container,
    bool IsDemo,
    ushort VendorId,
    ushort ProductId,
    ushort VersionNumber,
    ushort UsagePage,
    ushort Usage,
    int InputLength,
    int OutputLength,
    int FeatureLength,
    string Manufacturer,
    string Product,
    string Serial,
    LinkPoint[] Past);

public enum PadAsk { GetFeature, SetFeature, Pause, PauseOutput, Resume, ListenOn, ListenOff }

/// <param name="Data">Report data for <see cref="PadAsk.SetFeature"/>.</param>
public sealed record PadQuestion(long Id, int Pad, PadAsk What, byte Report = 0, byte[]? Data = null);

/// <param name="Text">Result of an order.</param>
public sealed record PadAnswer(long Id, bool Done, byte[]? Data = null, string? Text = null);

public enum OrderKind
{
    // Controllers, see IPadControl.
    UseHiding, Emulate, StopEmulation, Game, Light, Identify, ResetLight, Tester, Melody, EndMelody,
    Vibrate, EndVibration, MeasureGyro, CancelGyro, Choose,

    // App.
    HasPad, Seen, DemoPads, Replace, Reset, AccessChanged, WatchScreen, Drawing, Note, Events, Quit, Restart, Leave,

    // Drivers (Windows).
    DriverChanges, FreeDriver, UnhideAll,

    // Servers.
    StartPhones, StopPhones, StartPairing, StopPairing, ForgetPhone, StartOverlay, StopOverlay
}

/// <summary>State of <see cref="TesterLayer"/>.</summary>
public sealed record TesterValues(
    byte? Left, byte? Right, TriggerEffect? LeftTrigger, TriggerEffect? RightTrigger, MuteLed? MuteLed);

/// <param name="Id">0 if no reply is expected.</param>
/// <param name="Pad">Key of the controller.</param>
/// <param name="Value">A number, an enum value, or 1 for true.</param>
public sealed record WindowOrder(
    OrderKind What, string Pad = "", string Text = "", int Value = 0, TesterValues? Tester = null, long Id = 0);

/// <param name="Number">Sequence number for acknowledgements.</param>
public sealed record SettingsNews(long Number, JsonObject Patch);

/// <summary>Controller state other than the input.</summary>
public sealed record PadState(
    string Key,
    EmulationTarget Running = EmulationTarget.None,
    string Error = "",
    DelayStats? Delay = null,
    LightSource Light = LightSource.Usual,
    LightPreview Preview = LightPreview.None,
    bool MicMuted = false,
    bool IsNormalLight = true,
    bool HasChargingLeds = false,
    bool Streaming = false,
    bool IsIdle = false,
    GyroMeasuring Gyro = GyroMeasuring.None,
    double GyroProgress = 0,
    float[]? GyroRest = null,
    int[]? Gaps = null);

public sealed record PhonesState(
    RemoteServerState State, string Error, int Port, string? Code, string[] Connected);

public sealed record OverlayState(string Address, int Viewers, RemoteServerState State, string Error);

/// <param name="Selected">Key of the selected controller.</param>
/// <param name="Screen">Current colour of the screen effect, 0xRRGGBB.</param>
/// <param name="HasTray">The desktop displays the tray icon.</param>
public sealed record BackgroundState(
    PadState[] Pads, PhonesState Phones, OverlayState Overlay, string? Selected, string? Problem, int Screen,
    bool HasTray);

public sealed record HistoryNews(string Key, PadHistory History);

/// <summary>
/// With <see cref="Prepare"/>, the window process is started in advance because a notification is likely.
/// </summary>
public enum EventKind { Show, ShowMinimized, Toggle, Popup, Notice, Prepare, Reload, Edited, Quit }

/// <param name="Text">
/// Page tag. For <see cref="EventKind.Edited"/> the key of a controller, or null for the app settings.
/// </param>
/// <param name="All">For <see cref="EventKind.Edited"/>: all settings.</param>
/// <param name="X">Position of the click, null if unknown.</param>
/// <param name="Skin">Skin of the controller in a notification, which may have disconnected.</param>
public sealed record WindowEvent(
    EventKind What, string? Text = null, bool All = false, int? X = null, int? Y = null, Notice? Notice = null,
    PadSkin? Skin = null);

/// <param name="Welcome">First message with everything the window needs to start.</param>
/// <param name="Done">Number of the last <see cref="SettingsNews"/> included in <paramref name="Settings"/>.</param>
public sealed record FromBackground(
    LinkedPad? Came = null,
    int? Gone = null,
    PadAnswer? Answer = null,
    Welcome? Welcome = null,
    JsonObject? Settings = null,
    long Done = 0,
    BackgroundState? State = null,
    HistoryNews? History = null,
    WindowEvent? Event = null);

/// <param name="IsNew">First start of the app.</param>
public sealed record Welcome(JsonObject Settings, BackgroundState State, bool IsNew);

public sealed record FromWindow(
    PadQuestion? Question = null, SettingsNews? Settings = null, WindowOrder? Order = null);

[JsonSourceGenerationOptions(
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(FromBackground))]
[JsonSerializable(typeof(FromWindow))]
internal sealed partial class LinkJson : JsonSerializerContext;

internal static class Link
{
    /// <summary>
    /// Binary message with the input and output reports of the last <see cref="TogetherMs"/>. Each report has a header:
    /// controller number, kind, timestamp and length.
    /// </summary>
    public const byte Reports = 16;

    public const byte Input = 1, Output = 2, Microphone = 3;
    public const int HeadLength = 4 + 1 + 8 + 4;

    /// <summary>
    /// Reports are batched, because waking both processes for each one costs more than everything else. The delay is
    /// about half a frame, and every report keeps its own timestamp.
    /// </summary>
    public const int TogetherMs = 8;

    /// <summary>Large enough for all settings including skins and profiles.</summary>
    public const int LongestMessage = 64 * 1024 * 1024;

    /// <summary>App version. After an update, a process of the old version may still be running.</summary>
    public static string App { get; } = typeof(Link).Assembly.GetName().Version?.ToString() ?? "";

    /// <summary>Next to the settings.</summary>
    public const string Socket = "window.socket";
}
