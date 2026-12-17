// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using Dualsmith.Core;

namespace Dualsmith.Platform;

/// <summary>Watches /dev for connected and disconnected controllers.</summary>
internal sealed class PadSearch : IPadSearch
{
    private const string Devices = "/dev", Names = "hidraw*";

    private readonly FileSystemWatcher _watcher = new(Devices, Names)
    {
        // Permissions change shortly after the file is created, and also when our udev rule is installed.
        NotifyFilter = NotifyFilters.FileName | NotifyFilters.Attributes
    };

    public event Action<FoundPad>? Found;
    public event Action<string>? Lost;

    public PadSearch()
    {
        _watcher.Created += (_, e) => CheckPath(e.FullPath);
        // Ignores devices that are already open.
        _watcher.Changed += (_, e) => CheckPath(e.FullPath);
        _watcher.Deleted += (_, e) => Lost?.Invoke(e.FullPath);
        // Buffer overflow, some events are lost.
        _watcher.Error += (_, _) => CheckAll();
    }

    public void Start()
    {
        _watcher.EnableRaisingEvents = true;
        CheckAll();
    }

    private void CheckAll()
    {
        foreach (var path in Directory.EnumerateFiles(Devices, Names))
        {
            CheckPath(path);
        }
    }

    private void CheckPath(string path)
    {
        if (!IsPad(path)) return;

        // ".../1-2/1-2:1.3/0003:054C:0CE6.0001": the parent folder is the interface with the buttons.
        var part = Path.GetDirectoryName(DeviceFolder(path)) ?? "";
        Found?.Invoke(new(path, Path.GetFileName(path), LinuxSound.GetContainer(part), () => new HidDevice(path)));
    }

    // The sysfs folder of a device, which is readable even without access to the device.
    private static string SystemFolder(string path) => $"/sys/class/hidraw/{Path.GetFileName(path)}";

    /// <summary>Folder of the controller in /sys/devices, empty if it is gone.</summary>
    public static string DeviceFolder(string path)
    {
        // ".../0003:054C:0CE6.0001/hidraw/hidraw3". Resolve links first, otherwise ".." leads elsewhere.
        var real = Directory.ResolveLinkTarget(SystemFolder(path), true)?.FullName;
        return Path.GetDirectoryName(Path.GetDirectoryName(real)) ?? "";
    }

    private static bool IsPad(string path)
    {
        try
        {
            return File.ReadLines($"{SystemFolder(path)}/device/uevent").Any(SystemFiles.IsPadLine);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Already gone.
            return false;
        }
    }

    public bool IsGone(Win32Exception error) =>
        error.NativeErrorCode is Libc.NoSuchFile or Libc.NotConnected or Libc.NoSuchDevice;

    public void Dispose() => _watcher.Dispose();
}
