// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Hid;
using Windows.Devices.Enumeration;

namespace Dualsmith.Platform;

/// <summary>Notifies about connected and disconnected controllers.</summary>
internal sealed class PadSearch : IPadSearch
{
    private const string InstanceIdProperty = "System.Devices.DeviceInstanceId";
    public const string ContainerIdProperty = "System.Devices.ContainerId";
    private readonly DeviceWatcher _watcher;

    public event Action<FoundPad>? Found;
    public event Action<string>? Lost;

    public PadSearch()
    {
        // Usage page 0x01 (Generic Desktop), usage 0x05 (Game Pad).
        var selector = Windows.Devices.HumanInterfaceDevice.HidDevice.GetDeviceSelector(0x01, 0x05);
        _watcher = DeviceInformation.CreateWatcher(selector, new[] { InstanceIdProperty, ContainerIdProperty });
        _watcher.Added += OnAdded;
        _watcher.Removed += OnRemoved;
    }

    public void Start()
    {
        if (_watcher.Status is DeviceWatcherStatus.Created or DeviceWatcherStatus.Stopped
            or DeviceWatcherStatus.Aborted)
        {
            _watcher.Start();
        }
    }

    private static bool LooksLikeDualSense(string id)
    {
        var s = id.ToUpperInvariant();
        if (!s.Contains("054C")) return false;
        return s.Contains("0CE6") || s.Contains("0DF2");
    }

    private void OnAdded(DeviceWatcher sender, DeviceInformation info)
    {
        if (!LooksLikeDualSense(info.Id)) return;

        var instance = info.Properties.GetValueOrDefault(InstanceIdProperty) as string ?? "";
        var container = info.Properties.GetValueOrDefault(ContainerIdProperty) as Guid?;
        Found?.Invoke(new(info.Id, instance, container, () => Open(info.Id, instance)));
    }

    private void OnRemoved(DeviceWatcher sender, DeviceInformationUpdate update)
    {
        if (LooksLikeDualSense(update.Id))
        {
            Lost?.Invoke(update.Id);
        }
    }

    private static IHidDevice? Open(string path, string instance)
    {
        if (!HidDevice.TryGetIds(path, out var vendor, out var product))
        {
            throw new Win32Exception();
        }

        return DualSenseDevice.IsDualSense(vendor, product) ? HidDevice.Open(path, instance) : null;
    }

    // File not found, path not found, no such device, not connected.
    public bool IsGone(Win32Exception error) => error.NativeErrorCode is 2 or 3 or 433 or 1167;

    public void Dispose()
    {
        try { _watcher.Stop(); } catch { }
    }
}
