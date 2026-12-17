// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;

namespace Dualsmith.Platform;

/// <summary>Opens the desktop's settings, which are a different program on each desktop.</summary>
public sealed record DesktopSettings(string Program, string Page)
{
    private static readonly DesktopSettings[] ForSound =
    [
        new("gnome-control-center", "sound"), new("systemsettings", "kcm_pulseaudio"), new("pavucontrol", ""),
        new("pavucontrol-qt", "")
    ];

    private static readonly DesktopSettings[] ForBluetooth =
    [
        new("gnome-control-center", "bluetooth"), new("systemsettings", "kcm_bluetooth"), new("blueman-manager", "")
    ];

    private static readonly DesktopSettings[] ForNotifications =
    [
        new("gnome-control-center", "notifications"), new("systemsettings", "kcm_notifications"),
        new("xfce4-notifyd-config", "")
    ];

    /// <summary>Null if the desktop is not supported.</summary>
    public static DesktopSettings? Sound => GetFirst(ForSound);

    public static DesktopSettings? Bluetooth => GetFirst(ForBluetooth);

    public static DesktopSettings? Notifications => GetFirst(ForNotifications);

    /// <summary>Windows only.</summary>
    public static DesktopSettings? GameBar => null;

    public static bool IsKde => Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP")?.Contains("KDE") == true;

    // Tools of several desktops may be installed, so prefer those of the running one.
    private static DesktopSettings? GetFirst(DesktopSettings[] known) =>
        known.Where(s => IsInstalled(s.Program)).OrderByDescending(s => s.Program == "systemsettings" && IsKde)
            .FirstOrDefault();

    private static bool IsInstalled(string program) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries)
            .Any(folder => File.Exists(Path.Combine(folder, program)));

    public void Open()
    {
        var command = new ProcessStartInfo(Program) { UseShellExecute = false };
        if (Page != "")
        {
            command.ArgumentList.Add(Page);
        }

        using var _ = Process.Start(command);
    }
}
