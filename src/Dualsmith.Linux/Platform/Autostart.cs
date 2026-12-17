// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;

namespace Dualsmith.Platform;

/// <summary>Autostart entry in ~/.config/autostart, supported by all desktops.</summary>
internal static class Autostart
{
    public const string Argument = "--autostart";

    private static string Place => Path.Combine(
        Environment.GetFolderPath(
            Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        "autostart", "dualsmith.desktop");

    /// <summary>Path of the executable for restarting the app.</summary>
    public static string Program { get; } = SystemFiles.ProgramFile(
        Environment.ProcessPath!,
        Environment.GetEnvironmentVariable("APPIMAGE"),
        Environment.GetEnvironmentVariable("APPDIR"));

    public static bool IsOn => File.Exists(Place);

    /// <summary>Updates the entry if the executable has moved, for example after an AppImage update.</summary>
    public static void Renew()
    {
        if (Program == Environment.ProcessPath || !IsOn) return;

        try
        {
            var old = File.ReadAllText(Place);
            var entry = SystemFiles.WithProgram(old, Program, Argument);
            if (entry != old)
            {
                File.WriteAllText(Place, entry);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Once("Autostart", ex);
        }
    }

    public static void Set(bool on)
    {
        try
        {
            if (on)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Place)!);
                File.WriteAllText(Place, SystemFiles.AutostartEntry(Program, Argument));
            }
            else
            {
                File.Delete(Place);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Once("Autostart", ex);
        }
    }
}
