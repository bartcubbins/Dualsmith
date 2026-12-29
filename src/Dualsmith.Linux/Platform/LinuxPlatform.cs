// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Dualsmith.Core;
using Dualsmith.Core.Audio;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;

namespace Dualsmith.Platform;

/// <summary>Linux implementation of <see cref="IPlatform"/>.</summary>
internal sealed class LinuxPlatform : IPlatform
{
    private readonly VirtualMouse _mouse = new();
    private readonly VirtualKeyboard _keys;
    private readonly EventGrab _hiding = EventGrab.Shared;
    private readonly XboxBackend _xbox = new();
    private readonly Ds4Backend _ds4 = new();
    private readonly UsbIpBackend _usb = new();
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(20) };

    private LinuxPlatform()
    {
        _keys = new VirtualKeyboard(_mouse);
        // Required by GitHub.
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Dualsmith");
    }

    /// <summary>Must run first, because many static members depend on it.</summary>
    [ModuleInitializer]
    internal static void Register()
    {
        AppPlatform.Current = new LinuxPlatform();
        NativeLibrary.SetDllImportResolver(typeof(OpusEncoder).Assembly, FindLibrary);
    }

    // Distributions ship Opus with the version in the file name.
    private static nint FindLibrary(string name, System.Reflection.Assembly assembly, DllImportSearchPath? path) =>
        name == "opus" && NativeLibrary.TryLoad("libopus.so.0", out var library) ? library : 0;

    public IPadSearch SearchPads() => new PadSearch();

    /// <summary>Uses BlueZ over D-Bus.</summary>
    public bool DisconnectBluetooth(ulong mac)
    {
        var address = string.Join(':', BitConverter.GetBytes(mac).Take(6).Reverse().Select(b => $"{b:X2}"));
        try
        {
            using var process = Process.Start(new ProcessStartInfo("bluetoothctl")
            {
                ArgumentList = { "disconnect", address },
                UseShellExecute = false,
                RedirectStandardOutput = true
            })!;
            const int max = 5000;
            return process.WaitForExit(max) && process.ExitCode == 0;
        }
        catch (Win32Exception ex)
        {
            ErrorLog.Once("Bluetooth", ex);
            return false;
        }
    }

    public IMouseOutput Mouse => _mouse;
    public IKeyOutput Keys => _keys;

    /// <summary>In GNOME, the Super key shows all windows. In KDE, it opens the application menu.</summary>
    public KeyStroke? KeysFor(PadAction action)
    {
        const int print = 0x2C, logo = 0x5B;
        return action switch
        {
            PadAction.Screenshot => new(print),
            PadAction.TaskView => DesktopSettings.IsKde ? new('W', KeyModifiers.Win) : new(logo),
            _ => null
        };
    }

    public IPadHiding Hiding => _hiding;
    public IPrograms Programs { get; } = new RunningPrograms();
    public ISoundPlatform Sound { get; } = new LinuxSound();

    public IVirtualPadBackend GetBackend(EmulationTarget target) => target switch
    {
        EmulationTarget.DualSense => _usb,
        EmulationTarget.DualShock4 => _ds4,
        _ => _xbox
    };

    /// <summary>The Linux driver ignores the motors in the triggers, so Xbox Series has no advantage.</summary>
    public bool Supports(EmulationTarget target) => target != EmulationTarget.XboxSeries;

    public bool CanEmulate(EmulationTarget target, out string error) => GetBackend(target).IsAvailable(out error);

    public bool GameBarOpensWithPad => false;

    public (string Name, bool IsThere)[] Drivers =>
    [
        (_xbox.Name, _xbox.IsAvailable(out _)), (_ds4.Name, _ds4.IsAvailable(out _)),
        ("vhci-hcd", _usb.IsAvailable(out _))
    ];


    /// <summary>Null, as updates are installed by the user or the package manager.</summary>
    public IUpdateSetup? UpdateSetup => null;
    public bool HasStoreRules => false;
    public bool StartsWithSystem { get => Autostart.IsOn; set => Autostart.Set(value); }

    public double UsbMilliseconds => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

    public async Task<string?> Read(Uri address)
    {
        using var answer = await _http.GetAsync(address);
        if (answer.StatusCode == HttpStatusCode.NotFound) return null;

        return await answer.EnsureSuccessStatusCode().Content.ReadAsStringAsync();
    }

    /// <summary>Call after permissions were granted.</summary>
    public void AccessChanged()
    {
        _mouse.TryAgain();
        _keys.TryAgain();
    }

    public void Dispose()
    {
        _hiding.Dispose();
        _keys.Dispose();
        _mouse.Dispose();
    }
}
