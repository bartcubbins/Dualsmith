// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.Background;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;

namespace Dualsmith.Core;

/// <summary>Creates notifications for controllers and phones. Displaying them is up to the platform.</summary>
public sealed class NoticeFeed(Action<Notice> show)
{
    private const string Example = "example";

    private readonly Notices _notices = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    // Kept for notifications about disconnected controllers.
    private readonly Dictionary<string, PadSkin> _skins = [];

    /// <param name="seen">The app is in the foreground, so a notification is not needed.</param>
    public void Step(bool seen)
    {
        // Handled by the background process.
        if (WindowSide.Current != null) return;

        var settings = AppServices.Settings.Settings;
        foreach (var n in _notices.Step(_clock.Elapsed.TotalSeconds, AppServices.Devices.Devices.Select(GetPadState)))
        {
            var wanted = n.Kind switch
            {
                NoticeKind.Connection => settings.NotifyConnection,
                NoticeKind.Battery => settings.NotifyBattery,
                NoticeKind.Microphone => settings.NotifyMicrophone,
                _ => settings.NotifyGames,
            };
            // The window does not show the microphone state.
            if (wanted && (!seen || n.Kind == NoticeKind.Microphone))
            {
                show(n);
            }
        }

        // Also shown while the app is open, because the window does not indicate that something else is in control.
        foreach (var n in _notices.Phones(_clock.Elapsed.TotalSeconds, AppServices.Remote.Connected))
        {
            if (settings.NotifyPhones)
            {
                show(n);
            }
        }
    }

    /// <summary>Remembers the skin of a controller that may already be disconnected.</summary>
    internal void SetSkin(string key, PadSkin skin) => _skins[key] = skin;

    /// <summary>Announces a new version. A click opens the page with the download.</summary>
    public void ShowUpdate(Version newer) =>
        show(new(
            NoticeKind.Update,
            "update",
            Loc.F("notice.NewVersion", newer),
            Loc.T("notice.NewVersionMore"),
            NoticeLight.Blue));

    /// <summary>Shows a sample notification, even while the app is in front.</summary>
    public void ShowExample()
    {
        PadNow? pad = AppServices.Selected is { } selected ? GetPadState(selected.Device) : null;
        show(new(
            NoticeKind.Connection,
            Example,
            Loc.T("notice.Connected"),
            pad?.Name ?? "DualSense",
            NoticeLight.Blue,
            pad is { IsKnown: true } p ? new(p.Battery, p.Charging) : null));
    }

    private PadNow GetPadState(DualSenseDevice device)
    {
        var ctx = AppServices.GetContext(device);
        var s = device.State;

        if (ctx != null)
        {
            _skins[device.Key] = AppServices.GetSkin(ctx);
        }

        var target = ctx?.Running ?? EmulationTarget.None;
        return new(
            device.Key,
            AppServices.GetPlainName(device),
            device.IsBluetooth,
            s.IsFullReport,
            s.BatteryPercent,
            s.Charging,
            ctx?.Profile.Lighting.LowBatteryThreshold ?? 0,
            AppServices.GetName(target),
            target != EmulationTarget.None,
            ctx?.EmulationError ?? "",
            AppServices.Devices.SpareBluetooth(device) != null,
            ctx?.IsIdle == true,
            ctx == null ? "" : GameProfiles.Find(ctx.Profile, ctx.Profile.ActiveGame)?.Name ?? "",
            ctx?.Lighting.MicMuted == true,
            ctx != null && (ctx.Profile.Runs == target || ctx.EmulationError != ""));
    }

    /// <summary>Controller for the picture. The device is null if it has disconnected.</summary>
    public (PadSkin Skin, DualSenseDevice? Device) GetPad(Notice n)
    {
        var isAboutNone = n.Key == Example || n.Kind is NoticeKind.Phone or NoticeKind.Update;
        if (isAboutNone && AppServices.Selected is { } selected)
        {
            return (AppServices.GetSkin(selected), selected.Device);
        }

        return (
            _skins.GetValueOrDefault(n.Key) ?? PadSkin.All[0],
            AppServices.Devices.Devices.FirstOrDefault(d => d.Key == n.Key));
    }

    /// <summary>Sound file, or null to use the system sound.</summary>
    public static string? GetSound(Notice n) =>
        AppServices.Settings.Settings.NoticeTone == NoticeTone.Own ? NoticeSounds.GetFile(n) : null;

    /// <summary>Page to open on click.</summary>
    public static string GetPage(Notice n) => n.Kind switch
    {
        NoticeKind.Games => "emulation",
        NoticeKind.Phone => "phone",
        NoticeKind.Microphone => "sound",
        NoticeKind.Update => "settings",
        _ => "home"
    };
}

/// <summary>Colours of the notification cards.</summary>
public static class NoticeColors
{
    /// <summary>Colour of the glow and of the low battery warning.</summary>
    public static (byte R, byte G, byte B) GetGlowColor(NoticeLight light) => light switch
    {
        NoticeLight.Blue => (52, 120, 255),
        NoticeLight.Green => (34, 200, 92),
        NoticeLight.Red => (255, 72, 52),
        _ => (150, 160, 180),
    };

    /// <summary>Strength of the glow at its source.</summary>
    public static double GlowStrength(bool isLightTheme) => isLightTheme ? 0.28 : 0.38;

    /// <summary>Gradient stops of the glow. Must match Beam in Pad.hlsl.</summary>
    public static readonly (double At, double Part)[] Fading =
        [(0, 1), (0.12, 0.87), (0.25, 0.58), (0.5, 0.22), (0.75, 0.07), (1, 0)];

    /// <summary>Output report for the 3D model. Never sent to the controller.</summary>
    public static byte[] GetReport(NoticeLight light)
    {
        var (r, g, b) = light switch
        {
            NoticeLight.Blue => (5, 82, 255),
            NoticeLight.Green => (13, 217, 64),
            NoticeLight.Red => (255, 26, 8),
            _ => (0, 0, 0),
        };
        var o = new OutputState
        {
            LightR = (byte)r,
            LightG = (byte)g,
            LightB = (byte)b,
            // The centre LED.
            PlayerLeds = (byte)(light == NoticeLight.Off ? 0 : 0b00100),
        };

        return OutputReportBuilder.Build(o, false, 0, false, false);
    }
}
