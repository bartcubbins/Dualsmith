// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Microsoft.Win32;

namespace Dualsmith.Tray;

/// <summary>Colours of the taskbar and other system surfaces, whose theme is separate from that of apps.</summary>
public static class WindowsPanels
{
    public static bool AreLight => Registry.GetValue(
        @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
        "SystemUsesLightTheme",
        0) is 1;
}
