// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Microsoft.Win32;

namespace Dualsmith.Platform;

/// <summary>
/// Autostart through the "Run" registry key of the current user, which is also what Task Manager shows.
/// </summary>
public static class Autostart
{
    public const string Argument = "--autostart";

    private const string Name = "Dualsmith";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    private static string Command => $"\"{Environment.ProcessPath}\" {Argument}";

    /// <summary>True if autostart is enabled for this copy of the app.</summary>
    public static bool IsOn
    {
        get
        {
            if (StorePackage.IsUsed) return StorePackage.StartsWithWindows;

            using var run = Registry.CurrentUser.OpenSubKey(RunKey);
            if (!string.Equals(run?.GetValue(Name) as string, Command, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            // Task Manager keeps the entry and stores its state here: an odd first byte means disabled.
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
            return approved?.GetValue(Name) is not byte[] { Length: > 0 } mark || (mark[0] & 1) == 0;
        }
    }

    public static void Set(bool on)
    {
        if (StorePackage.IsUsed)
        {
            StorePackage.StartsWithWindows = on;
            return;
        }

        using var run = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on)
        {
            run.SetValue(Name, Command);
        }
        else
        {
            run.DeleteValue(Name, false);
        }

        using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, true);
        approved?.DeleteValue(Name, false);
    }
}
