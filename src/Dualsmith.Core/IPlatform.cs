// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using Dualsmith.Core.Audio;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Hid;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core;

/// <summary>Platform services that differ between Windows and Linux.</summary>
public interface IPlatform : IDisposable
{
    IPadSearch SearchPads();

    /// <summary>Disconnects Bluetooth, which turns the controller off.</summary>
    bool DisconnectBluetooth(ulong mac);

    IMouseOutput Mouse { get; }
    IKeyOutput Keys { get; }

    /// <summary>Keys that trigger this action on the desktop, null if it is not available here.</summary>
    KeyStroke? KeysFor(PadAction action);
    IPadHiding Hiding { get; }
    IPrograms Programs { get; }
    ISoundPlatform Sound { get; }

    IVirtualPadBackend GetBackend(EmulationTarget target);

    /// <summary>Whether this emulation exists here at all. It may still need a driver.</summary>
    bool Supports(EmulationTarget target) => true;

    /// <param name="error">Text key or message, empty if available.</param>
    bool CanEmulate(EmulationTarget target, out string error);

    /// <summary>Whether the guide button of an Xbox controller opens Game Bar.</summary>
    bool GameBarOpensWithPad { get; }

    /// <summary>Required drivers and whether they are present, for problem reports.</summary>
    (string Name, bool IsThere)[] Drivers { get; }

    /// <summary>Store the app was installed from, or null.</summary>
    IAppStore? Store => null;

    /// <summary>Installs updates, null if not supported.</summary>
    IUpdateSetup? UpdateSetup { get; }

    /// <summary>A driver installer is running.</summary>
    bool IsInstalling => false;

    /// <summary>Store policy: the app may not install drivers.</summary>
    bool HasStoreRules { get; }

    bool StartsWithSystem { get; set; }

    /// <summary>Milliseconds since boot, using the clock behind the USB frame numbers.</summary>
    double UsbMilliseconds { get; }

    /// <summary>Downloads text, null if it is not available.</summary>
    Task<string?> Read(Uri address);
}

/// <summary>The current platform. Must be set at startup.</summary>
public static class AppPlatform
{
    public static IPlatform Current
    {
        get => field ?? throw new InvalidOperationException("The platform is not set");
        set;
    }
}

/// <param name="Path">Uniquely identifies the connection.</param>
/// <param name="InstanceId">Id for <see cref="IPadHiding"/>.</param>
/// <param name="Container">Shared by all functions of a device, including its audio device.</param>
/// <param name="Open">Null for unsupported devices.</param>
public sealed record FoundPad(string Path, string InstanceId, Guid? Container, Func<IHidDevice?> Open);

/// <summary>Detects connected and disconnected controllers. Events may be raised on any thread.</summary>
public interface IPadSearch : IDisposable
{
    event Action<FoundPad>? Found;

    /// <summary>The argument is <see cref="FoundPad.Path"/>.</summary>
    event Action<string>? Lost;

    void Start();

    /// <summary>The device could not be opened because it was unplugged.</summary>
    bool IsGone(Win32Exception error);
}

/// <summary>Hides the real controller from games to avoid double input.</summary>
public interface IPadHiding
{
    bool IsAvailable(out string error);
    bool Hide(string instanceId, out string error);
    bool Unhide(string instanceId);
}

/// <summary>Information about running programs.</summary>
public interface IPrograms
{
    /// <summary>Program in the foreground, or a running game if the system does not report it.</summary>
    FrontProgram GetForeground(IReadOnlyList<GameProfile> games);

    bool IsRunning(int id);

    /// <summary>
    /// Foreground process, 0 for the desktop or if unknown. Null while it is this app, since the user is only checking
    /// something.
    /// </summary>
    int? InFront { get; }

    /// <summary>Programs with an open window, used to pick a game.</summary>
    List<(string Program, string Title, string File)> Open();
}

/// <summary>Why the Bluetooth microphone does not work well.</summary>
/// <param name="Text">Localised message.</param>
/// <param name="Link">Link to the discussion of the fix, null once it is available.</param>
public sealed record MicrophoneProblem(string Text, Uri? Link)
{
    public bool HasLink => Link != null;
}

/// <summary>Audio of the PC and of controllers connected by cable.</summary>
public interface ISoundPlatform
{
    /// <summary>Available output devices.</summary>
    Task<List<(string Id, string Name)>> Outputs();

    /// <summary>Captures everything played on an output.</summary>
    /// <param name="output">Device id, null for the default output.</param>
    /// <param name="controllersToo">Also listens to the output of a controller. Only for sound that is not played
    /// again.</param>
    IPcSound Listen(string? output, bool controllersToo = false);

    /// <summary>Captures the audio of a process and its children.</summary>
    IPcSound ListenTo(int process);

    /// <summary>Null if the system has no microphone for this controller.</summary>
    Task<IMicrophone?> Record(Guid? container);

    /// <summary>Null if there is none.</summary>
    MicrophoneProblem? BluetoothMicrophoneProblem => null;

    /// <summary>Plays a microphone recording on the PC and returns when it has finished.</summary>
    Task Play(short[] samples);

    /// <summary>
    /// Plays <see cref="Melody"/> on a controller connected by cable until it ends or is disposed. Null if the system
    /// cannot do it.
    /// </summary>
    Task<IDisposable?> PlayMelody(AudioLayer audio, AudioPath path, Guid? container);

    /// <summary>
    /// Opens the haptic motors of a controller connected by cable, which are two channels of its audio device. Null if
    /// not available. Can take a moment.
    /// </summary>
    IMotorOutput? OpenMotors(Guid container);

    /// <summary>Null if the system does not support it.</summary>
    IRecorders? Recorders => null;

    /// <summary>Raises the priority of the current thread until disposed.</summary>
    IDisposable RaiseThreadPriority();

    IPreciseTimer CreateTimer();
}

public interface IPcSound : ISoundSource
{
    /// <summary>Number of blocks that will be read right away and must not be dropped as outdated.</summary>
    int Behind { get; set; }
}

public interface IMotorOutput : IDisposable
{
    /// <summary>
    /// Plays 48 kHz audio with four channels: stereo sound, then the left and right motor. Data that arrives too early
    /// is dropped to keep the latency low.
    /// </summary>
    /// <returns>False if the controller has disconnected.</returns>
    bool Write(ReadOnlySpan<short> samples);
}

/// <summary>Programs that record or stream the audio of games, such as OBS and Discord.</summary>
public interface IRecorders
{
    /// <summary>
    /// Mutes the recording of everything that is sent to a controller, which includes the haptics. The controller itself
    /// keeps playing. Only affects programs that are recording now.
    /// </summary>
    /// <param name="on">False restores what was muted.</param>
    void Mute(bool on);

    /// <summary>Text key: why something is not muted at the moment. Empty if there is no reason.</summary>
    string Problem { get; }
}

/// <summary>More precise than Thread.Sleep.</summary>
public interface IPreciseTimer : IDisposable
{
    void Wait(double seconds);
}
