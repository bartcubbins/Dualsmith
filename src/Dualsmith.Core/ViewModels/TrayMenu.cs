// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.DualSense;

namespace Dualsmith.ViewModels;

/// <param name="IsOn">Null if it is not a toggle.</param>
public sealed record TrayMenuItem(string Text, Action Run, bool? IsOn = null);

/// <summary>
/// Context menu of the tray icon with a few quick actions. Settings of the controllers are in the popup instead.
/// </summary>
public static class TrayMenu
{
    /// <summary>Not cached, because controllers and battery levels change.</summary>
    /// <param name="open">Opens the window with this page, or the last one.</param>
    /// <param name="edited">Called when an open page may show outdated values.</param>
    /// <returns>The first item is the default action. Null is a separator.</returns>
    public static List<TrayMenuItem?> Create(Action<string?> open, Action edited, Action quit)
    {
        var pads = AppServices.NamedDevices();
        var selected = AppServices.Selected;
        List<TrayMenuItem?> items = [new(Loc.T("common.Open"), () => open(null)), null];

        foreach (var (device, name) in pads)
        {
            items.Add(new TrayMenuItem(GetText(device, name), () =>
            {
                AppServices.Devices.Choose(device);
                open("home");
            }, pads.Count > 1 ? device == selected?.Device : null));
        }

        if (pads.Count > 0)
        {
            items.Add(null);
        }

        if (selected != null)
        {
            var trackpad = selected.Profile.Trackpad;
            items.Add(new TrayMenuItem(Loc.T("common.TouchpadAsAMouse"), () =>
            {
                trackpad.Enabled = !trackpad.Enabled;
                selected.SettingsChanged();
            }, trackpad.Enabled));
        }

        var settings = AppServices.Settings.Settings;
        items.Add(new TrayMenuItem(Loc.T("settings.Notifications"), () =>
        {
            settings.Notifies = !settings.Notifies;
            AppServices.Settings.Save();
            edited();
        }, settings.Notifies));
        items.Add(new TrayMenuItem(Loc.T("app.Settings"), () => open("settings")));
        items.Add(null);

        if (selected is { Device: { IsBluetooth: true } pad })
        {
            // Waits for the controller, so do not block this thread.
            items.Add(new TrayMenuItem(
                Loc.T("tray.TurnOffTheController"), () => Task.Run(pad.DisconnectBluetooth)));
        }

        items.Add(new TrayMenuItem(Loc.T("common.Exit"), quit));
        return items;
    }

    /// <summary>Tray icon tooltip.</summary>
    public static string Tip()
    {
        var pads = AppServices.NamedDevices();
        return pads.Count == 0
            ? $"Dualsmith\n{Loc.T("common.NoControllerConnected")}"
            : string.Join('\n', pads.Select(p => GetText(p.Device, p.Name)));
    }

    private static string GetText(DualSenseDevice device, string name) =>
        device.State is { IsFullReport: true } state ? $"{name}: {Battery.Text(state)}" : name;
}
