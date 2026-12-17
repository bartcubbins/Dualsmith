// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;

namespace Dualsmith.Platform;

/// <summary>Parses and creates system text files.</summary>
internal static class SystemFiles
{
    /// <summary>Example: "HID_ID=0003:0000054C:00000CE6" (bus, vendor, product).</summary>
    public static bool IsPadLine(string line)
    {
        const string start = "HID_ID=";
        if (!line.StartsWith(start) || line[start.Length..].Split(':') is not [_, var vendor, var product])
        {
            return false;
        }

        return ushort.TryParse(vendor.AsSpan(Math.Max(0, vendor.Length - 4)), NumberStyles.HexNumber, null, out var v)
            && ushort.TryParse(product.AsSpan(Math.Max(0, product.Length - 4)), NumberStyles.HexNumber, null, out var p)
            && DualSenseDevice.IsDualSense(v, p);
    }

    /// <summary>Example: "hs  0002 004 000 00000000 000000 0-0" (speed, port, status).</summary>
    public static int FreePort(IEnumerable<string> status)
    {
        const string free = "004", highSpeed = "hs";
        foreach (var line in status)
        {
            if (line.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [highSpeed, var port, free, ..])
            {
                return int.Parse(port, CultureInfo.InvariantCulture);
            }
        }

        throw new IOException(Loc.T("emulation.NoFreeVirtualPort"));
    }

    /// <summary>
    /// Path for launching the app. For an AppImage this is the image itself, because its mount point changes every
    /// time. The environment variables of an AppImage are inherited by child processes, so they are only used if the
    /// app is inside the mount point.
    /// </summary>
    /// <param name="image">The APPIMAGE variable: path of the file.</param>
    /// <param name="mounted">The APPDIR variable: mount point.</param>
    public static string ProgramFile(string process, string? image, string? mounted) =>
        !string.IsNullOrEmpty(image)
        && !string.IsNullOrEmpty(mounted)
        && process.StartsWith(mounted.TrimEnd('/') + '/', StringComparison.Ordinal)
            ? image
            : process;

    /// <summary>Replaces the command and keeps changes the desktop may have made.</summary>
    public static string WithProgram(string entry, string program, string argument) =>
        string.Join('\n', entry.Split('\n').Select(line =>
            line.StartsWith("Exec=", StringComparison.Ordinal) ? $"Exec={Quote(program)} {argument}" : line));

    /// <summary>Autostart entry in .desktop format.</summary>
    public static string AutostartEntry(string program, string argument) =>
        $"""
        [Desktop Entry]
        Type=Application
        Name=Dualsmith
        Exec={Quote(program)} {argument}

        """;

    // Escapes reserved characters as required by the Desktop Entry Specification.
    private static string Quote(string program)
    {
        var text = program;
        foreach (var sign in new[] { "\\", "\"", "`", "$" })
        {
            text = text.Replace(sign, "\\" + sign);
        }

        // Desktop entries have their own escaping for backslashes, and % starts a field code.
        return $"\"{text.Replace("\\", "\\\\").Replace("%", "%%")}\"";
    }
}
