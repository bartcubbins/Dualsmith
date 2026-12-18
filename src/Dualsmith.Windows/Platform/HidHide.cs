// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using System.Text;
using Dualsmith.Core;
using Microsoft.Win32.SafeHandles;

namespace Dualsmith.Platform;

/// <summary>
/// Minimal client for the control device of the HidHide filter driver (\\.\HidHide). Hides the physical controller from
/// other programs, while this app is on the allow list.
/// </summary>
public sealed class HidHide : IPadHiding
{
    private const uint IoctlGetWhitelist = 0x80016000;
    private const uint IoctlSetWhitelist = 0x80016004;
    private const uint IoctlGetBlacklist = 0x80016008;
    private const uint IoctlSetBlacklist = 0x8001600C;
    private const uint IoctlGetActive = 0x80016010;
    private const uint IoctlSetActive = 0x80016014;

    private static SafeFileHandle Open() =>
        Native.CreateFile(
            @"\\.\HidHide",
            Native.GENERIC_READ,
            Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
            IntPtr.Zero,
            Native.OPEN_EXISTING,
            0,
            IntPtr.Zero);

    /// <summary>Installed and accessible, which may require administrator rights.</summary>
    public bool IsAvailable(out string error)
    {
        using var h = Open();
        if (h.IsInvalid)
        {
            var e = Marshal.GetLastWin32Error();
            error = e switch
            {
                2 => "emulation.HidHideIsNotInstalled",
                5 => "emulation.NoAccessToHidHideRunAs",
                _ => Loc.F("emulation.HidHideIsUnavailableCode", e),
            };
            return false;
        }

        error = IsRemoved() ? "emulation.HidHideWaitsForRestart" : "";
        return error == "";
    }

    // A removed driver keeps running until Windows restarts, but its package is gone at once.
    private static bool IsRemoved()
    {
        var packages = Path.Combine(Environment.SystemDirectory, @"DriverStore\FileRepository");
        return !Directory.EnumerateDirectories(packages, "hidhide.inf_*").Any();
    }

    // Returns null if the driver does not respond. This is different from an empty list: writing that back would remove
    // the entries of other programs.
    private static List<string>? GetList(SafeFileHandle h, uint ioctl)
    {
        Native.DeviceIoControl(h, ioctl, null, 0, null, 0, out var needed, IntPtr.Zero);
        if (needed <= 0)
        {
            needed = 4096;
        }

        var buf = new byte[needed];
        if (!Native.DeviceIoControl(h, ioctl, null, 0, buf, buf.Length, out var got, IntPtr.Zero))
        {
            return null;
        }

        return Encoding.Unicode.GetString(buf, 0, got).Split('\0', StringSplitOptions.RemoveEmptyEntries).ToList();
    }

    private static bool SetList(SafeFileHandle h, uint ioctl, IEnumerable<string> items)
    {
        var s = string.Join("\0", items) + "\0\0";
        var buf = Encoding.Unicode.GetBytes(s);
        return Native.DeviceIoControl(h, ioctl, buf, buf.Length, null, 0, out _, IntPtr.Zero);
    }

    // Converts C:\path\app.exe to \Device\HarddiskVolumeN\path\app.exe as HidHide expects.
    private static string ToDevicePath(string path)
    {
        var root = Path.GetPathRoot(path)!.TrimEnd('\\');
        var sb = new StringBuilder(1024);
        return Native.QueryDosDevice(root, sb, sb.Capacity) == 0 ? path : sb + path[root.Length..];
    }

    public bool Hide(string deviceInstanceId, out string error)
    {
        error = "";
        using var h = Open();
        if (h.IsInvalid)
        {
            IsAvailable(out error);
            return false;
        }

        try
        {
            var me = ToDevicePath(Environment.ProcessPath!);

            if (GetList(h, IoctlGetWhitelist) is not { } white || GetList(h, IoctlGetBlacklist) is not { } black)
            {
                error = Loc.F("emulation.HidHideIsUnavailableCode", Marshal.GetLastWin32Error());
                return false;
            }

            if (!white.Contains(me, StringComparer.OrdinalIgnoreCase))
            {
                white.Add(me);
                SetList(h, IoctlSetWhitelist, white);
            }

            if (!black.Contains(deviceInstanceId, StringComparer.OrdinalIgnoreCase))
            {
                black.Add(deviceInstanceId);
                if (!SetList(h, IoctlSetBlacklist, black))
                {
                    error = Loc.F("emulation.CouldNotAddTheDeviceTo", Marshal.GetLastWin32Error());
                    return false;
                }
            }

            var active = new byte[] { 1 };
            Native.DeviceIoControl(h, IoctlSetActive, active, 1, null, 0, out _, IntPtr.Zero);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>Programs that opened the device before it was hidden still have access.</summary>
    public static bool IsHidden(string deviceInstanceId)
    {
        using var h = Open();
        var active = new byte[1];

        return !h.IsInvalid
            && Native.DeviceIoControl(h, IoctlGetActive, null, 0, active, 1, out _, IntPtr.Zero)
            && active[0] != 0
            && GetList(h, IoctlGetBlacklist) is { } black
            && black.Contains(deviceInstanceId, StringComparer.OrdinalIgnoreCase);
    }

    public bool Unhide(string deviceInstanceId)
    {
        using var h = Open();
        if (h.IsInvalid) return false;
        if (GetList(h, IoctlGetBlacklist) is not { } black) return false;

        var removed = black.RemoveAll(b => string.Equals(b, deviceInstanceId, StringComparison.OrdinalIgnoreCase)) > 0;
        return !removed || SetList(h, IoctlSetBlacklist, black);
    }
}
