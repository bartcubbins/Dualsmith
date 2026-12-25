// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Dualsmith.Core;
using Dualsmith.Core.Audio;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;

namespace Dualsmith.Platform;

/// <summary>Windows implementation of <see cref="IPlatform"/>.</summary>
internal sealed class WindowsPlatform : IPlatform
{
    /// <summary>Must run first, because many static members depend on it.</summary>
    [ModuleInitializer]
    internal static void Register() => AppPlatform.Current = new WindowsPlatform();

    public IPadSearch SearchPads() => new PadSearch();
    public bool DisconnectBluetooth(ulong mac) => BluetoothHelper.Disconnect(mac);

    public IMouseOutput Mouse { get; } = new SystemMouse();
    public IKeyOutput Keys { get; } = new SystemKeys();

    public KeyStroke? KeysFor(PadAction action) => action switch
    {
        PadAction.Screenshot => new(0x2C, KeyModifiers.Win),
        PadAction.GameBar => new('G', KeyModifiers.Win),
        PadAction.TaskView => new(0x09, KeyModifiers.Win),
        PadAction.ScreenKeyboard => new('O', KeyModifiers.Win | KeyModifiers.Ctrl),
        _ => null
    };

    public IPadHiding Hiding { get; } = HiddenPads.OfThisApp();
    public IPrograms Programs { get; } = new OpenPrograms();
    public ISoundPlatform Sound { get; } = new WindowsSound();

    public IVirtualPadBackend GetBackend(EmulationTarget target) => WindowsDrivers.PadBackend;

    public bool CanEmulate(EmulationTarget target, out string error)
    {
        if (!AppServices.IsDriverChanging) return WindowsDrivers.PadBackend.IsAvailable(out error);

        error = "emulation.TheDriverIsBeingChanged";
        return false;
    }

    public bool GameBarOpensWithPad => GameBar.OpensWithPad;

    public (string Name, bool IsThere)[] Drivers =>
    [
        ("USBip", WindowsDrivers.PadBackend.IsAvailable(out _)),
        ("HidHide", Hiding.IsAvailable(out _)),
    ];

    public IAppStore? Store { get; } = StorePackage.IsUsed ? new MicrosoftStore() : null;
    public IUpdateSetup? UpdateSetup { get; } = AppSetup.Find();
    public bool IsInstalling => WindowsDrivers.Pads.IsBusy || WindowsDrivers.Hiding.IsBusy;
    public bool HasStoreRules => StorePackage.HasStoreRules;
    public bool StartsWithSystem { get => Autostart.IsOn; set => Autostart.Set(value); }

    public double UsbMilliseconds
    {
        get
        {
            QueryInterruptTimePrecise(out var time);
            // From 100 ns.
            return time / 10_000.0;
        }
    }

    [DllImport("api-ms-win-core-realtime-l1-1-1.dll")]
    private static extern void QueryInterruptTimePrecise(out ulong time);

    public async Task<string?> Read(Uri address)
    {
        // The .NET client adds 3 MB to the executable.
        using var client = new Windows.Web.Http.HttpClient();
        // A user agent is required by GitHub.
        client.DefaultRequestHeaders.TryAppendWithoutValidation("User-Agent", "Dualsmith");
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var answer = await client.GetAsync(address).AsTask(limit.Token);
        if (answer.StatusCode == Windows.Web.Http.HttpStatusCode.NotFound) return null;

        answer.EnsureSuccessStatusCode();
        return await answer.Content.ReadAsStringAsync().AsTask(limit.Token);
    }

    public void Dispose() => WindowsDrivers.PadBackend.Dispose();
}

internal sealed class WindowsSound : ISoundPlatform
{
    public Task<List<(string Id, string Name)>> Outputs() => AudioOutputs.Find();
    public IPcSound Listen(string? output, bool controllersToo) => new PcSound(output, controllersToo);
    public IPcSound ListenTo(int process) => new ProgramSound(process);
    public Task<IMicrophone?> Record(Guid? container) => MicrophoneRecorder.Start(container);
    public Task Play(short[] samples) => MicrophoneRecorder.Play(samples);

    public Task<IDisposable?> PlayMelody(AudioLayer audio, AudioPath path, Guid? container) =>
        ControllerMelody.Start(audio, path, container);

    public IMotorOutput? OpenMotors(Guid container) => CableMotors.Open(container);

    public IRecorders? Recorders { get; } = new Recorders();
    public IDisposable RaiseThreadPriority() => new SoundThread();
    public IPreciseTimer CreateTimer() => new PreciseTimer();
}

/// <summary>Drivers required for emulation.</summary>
internal static class WindowsDrivers
{
    public static IVirtualPadBackend PadBackend { get; } = new UsbIpBackend();

    public static DriverInstaller Pads { get; } = DriverInstaller.UsbIp(
        () => PadBackend.IsAvailable(out _), AppServices.StopEmulation);

    /// <summary>A hidden controller would be invisible to all programs after a restart.</summary>
    public static DriverInstaller Hiding { get; } = new(
        DriverPackage.HidHide,
        () => AppPlatform.Current.Hiding.IsAvailable(out _),
        AppServices.UnhideAll,
        "HidHide");

    public static DriverVersions Versions { get; } = new(
        AppServices.Settings.Settings, AppServices.Settings.Save, GetNewest, () => DateTime.UtcNow);

    static WindowsDrivers() => Pads.Changed += () => AppServices.IsDriverChanging = Pads.IsBusy;

    // The latest version of a driver. Its tag may have four components.
    private static async Task<Version?> GetNewest(string repository) =>
        await Homepage.NewestTag(repository) is { } tag ? DriverVersions.Parse(tag) : null;
}
