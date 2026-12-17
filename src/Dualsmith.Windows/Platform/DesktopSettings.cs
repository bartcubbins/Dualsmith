// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;

namespace Dualsmith.Platform;

/// <summary>Opens pages of the Windows settings.</summary>
public sealed class DesktopSettings
{
    private readonly string _page;

    private DesktopSettings(string page) => _page = page;

    public static DesktopSettings? Bluetooth { get; } = new("bluetooth");
    public static DesktopSettings? Sound { get; } = new("sound");
    public static DesktopSettings? Notifications { get; } = new("notifications");
    public static DesktopSettings? GameBar { get; } = new("gaming-gamebar");

    public void Open()
    {
        using var _ = Process.Start(new ProcessStartInfo($"ms-settings:{_page}") { UseShellExecute = true });
    }
}
