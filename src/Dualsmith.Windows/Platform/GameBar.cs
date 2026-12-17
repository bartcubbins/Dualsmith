// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Microsoft.Win32;

namespace Dualsmith.Platform;

/// <summary>Detects whether the Xbox Game Bar reacts to the controller.</summary>
internal static class GameBar
{
    // The registry key with the installed packages of the user.
    private const string Packages =
        @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";

    /// <summary>
    /// "Allow your controller to open Game Bar" in the Windows settings. Enabled if the value is missing.
    /// </summary>
    public static bool OpensWithPad
    {
        get
        {
            using var settings = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\GameBar");
            return settings?.GetValue("UseNexusForGameBarEnabled") is not 0 && IsInstalled;
        }
    }

    private static bool IsInstalled
    {
        get
        {
            using var packages = Registry.CurrentUser.OpenSubKey(Packages);
            return packages?.GetSubKeyNames()
                .Any(name => name.StartsWith("Microsoft.XboxGamingOverlay_", StringComparison.Ordinal)) == true;
        }
    }
}
