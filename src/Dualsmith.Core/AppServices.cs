// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Audio;
using Dualsmith.Core.Background;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Hid;
using Dualsmith.Core.History;
using Dualsmith.Core.Overlay;
using Dualsmith.Core.Remote;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;

namespace Dualsmith.Core;

/// <summary>Application-wide singletons.</summary>
public static class AppServices
{
    private static readonly object Lock = new();
    private static readonly Dictionary<DualSenseDevice, DeviceContext> Contexts = new();

    // Set if the background process owns the controllers. Null if there is only one process.
    private static readonly WindowSide? Window = WindowSide.Current;

    public static SettingsStore Settings { get; } = Window?.Settings ?? new();

    public static string Icons { get; } = Path.Combine(Settings.Folder, "icons");

    public static HistoryStore History { get; } = new(Path.Combine(
        Settings.Folder, "history.json")) { IsCopy = Window != null };

    public static DeviceManager Devices { get; } = new();

    /// <summary>Releases the emulation driver before it is changed. Returns once it is no longer in use.</summary>
    internal static void StopEmulation() => RunOnAll(OrderKind.FreeDriver, c => c.StopEmulation());

    /// <summary>Same for the driver that hides controllers.</summary>
    internal static void UnhideAll() => RunOnAll(OrderKind.UnhideAll, c => c.RevealPad());

    private static void RunOnAll(OrderKind order, Action<DeviceContext> action)
    {
        if (Window != null)
        {
            Task.Run(() => Window.Link.SendOrderAndWait(new(order))).Wait();
        }
        else
        {
            ForEach(action);
        }
    }

    /// <summary>True while the emulation driver is being installed or removed and must not be used.</summary>
    public static bool IsDriverChanging
    {
        get => _isDriverChanging;
        set
        {
            if (value == _isDriverChanging) return;

            _isDriverChanging = value;
            Window?.Link.SendOrder(new(OrderKind.DriverChanges, Value: value ? 1 : 0));
        }
    }

    private static volatile bool _isDriverChanging;

    /// <summary>
    /// True while an update or a driver is being installed. This process has to wait for it to finish.
    /// </summary>
    public static bool IsInstalling => UpdateInstall.IsBusy || AppPlatform.Current.IsInstalling;

    internal static void ForEach(Action<DeviceContext> action)
    {
        List<DeviceContext> all;
        lock (Lock)
        {
            all = [.. Contexts.Values];
        }

        all.ForEach(action);
    }

    public static CalibrationBackups Backups { get; } =
        new(Path.Combine(Settings.Folder, "calibration-backups"));

    /// <summary>Remote control from the phone.</summary>
    public static IRemoteServer Remote { get; } =
        Window?.Phones ?? (IRemoteServer)new RemoteServer(
            new RemotePads(),
            Settings.Settings.Remote,
            Settings.Save,
            Path.Combine(Settings.Folder, "remote.pfx"));

    /// <summary>Serves the controller overlay for OBS.</summary>
    public static IOverlayServer Overlay { get; } = Window?.Overlay ?? (IOverlayServer)new OverlayServer(
        () => Selected is { } c ? new OverlayPad(c) : null, Settings.Settings.Overlay);

    private static readonly RecordingWatcher Recordings = new(
        AppPlatform.Current.Sound.Recorders, () => Settings.Settings.MuteHapticsInRecordings);

    public static Updates Updates { get; } = new(
        Settings.Settings, Settings.Save, Updates.Current, Homepage.Releases, () => DateTime.UtcNow);

    public static UpdateInstall UpdateInstall { get; } = new(
        AppPlatform.Current.UpdateSetup, SignedSums.Key, AppPlatform.Current.Store);

    /// <summary>Switches profiles when a game starts or exits.</summary>
    public static GameWatcher Games { get; } = new(() =>
    {
        lock (Lock)
        {
            return Contexts.Values.ToArray();
        }
    });

    /// <summary>The app window is in front and the selected controller navigates it.</summary>
    public static bool AppHasPad
    {
        get => _appHasPad;
        set
        {
            if (value == _appHasPad) return;

            _appHasPad = value;
            Window?.Link.SendOrder(new(OrderKind.HasPad, Value: value ? 1 : 0));
        }
    }

    private static volatile bool _appHasPad;

    /// <summary>PS was pressed to show or hide the app. Raised on a background thread.</summary>
    public static event Action? AppRequested;
    internal static void RequestApp() => AppRequested?.Invoke();

    /// <summary>
    /// A shortcut or a game changed the settings of a controller. The flag is true if everything changed. Raised on a
    /// background thread.
    /// </summary>
    public static event Action<DeviceContext, bool>? Edited;

    /// <summary>See <see cref="Effects.LightingLayer.MuteToggled"/>.</summary>
    public static event Action? MuteToggled;

    internal static void NotifyEdited(string key, bool all) => ForEach(c =>
    {
        if (c.Device.Key == key)
        {
            Edited?.Invoke(c, all);
        }
    });

    public static DeviceContext? Selected
    {
        get
        {
            var d = Devices.Selected;
            lock (Lock)
            {
                return d != null && Contexts.TryGetValue(d, out var c) ? c : null;
            }
        }
    }

    public static DeviceContext? GetContext(DualSenseDevice device)
    {
        lock (Lock)
        {
            return Contexts.GetValueOrDefault(device);
        }
    }

    /// <summary>Connected controllers with distinguishable names.</summary>
    public static List<(DualSenseDevice Device, string Name)> NamedDevices()
    {
        var devices = Devices.Devices;
        var names =
            DeviceNames.GetNames(devices.Select(d =>
                (d.DisplayName, BodyColor.Find(GetContext(d)?.Profile.BodyColor)?.Name)).ToList());
        return devices.Zip(names).ToList();
    }

    /// <summary>Name without the connection type.</summary>
    public static string GetPlainName(DualSenseDevice device) =>
        (NamedDevices().FirstOrDefault(d => d.Device == device).Name ?? device.DisplayName)
            .Replace(" (Bluetooth)", "")
            .Replace(" (USB)", "");

    /// <summary>Skin chosen for this controller, or the one closest to its real colour.</summary>
    public static PadSkin GetSkin(DeviceContext ctx) => Settings.Settings.GetSkin(ctx.Profile, GetRealSkin(ctx));

    /// <summary>Skin closest to the real colour, white without a controller.</summary>
    public static PadSkin GetRealSkin(DeviceContext? ctx) => PadSkin.Find(BodyColor.Find(ctx?.Profile.BodyColor)?.Skin);

    public static string GetName(EmulationTarget target) => target switch
    {
        EmulationTarget.DualSense => "DualSense (USB)",
        EmulationTarget.DualShock4 => "DualShock 4",
        EmulationTarget.Xbox360 => "Xbox 360",
        EmulationTarget.XboxSeries => "Xbox Series",
        _ => "DualSense",
    };

    public static void Start()
    {
        PadStills.Saved = () => [.. PadSkin.All, .. Settings.Settings.OwnSkins];
        Devices.DeviceAdded += d =>
        {
            var ctx = new DeviceContext(d, Settings.GetProfile(d.Key));
            ctx.Edited += (c, all) => Edited?.Invoke(c, all);
            ctx.Lighting.MuteToggled += () => MuteToggled?.Invoke();

            lock (Lock)
            {
                Contexts[d] = ctx;
            }

            if (Window != null)
            {
                Window.InitializeDevice(ctx);
                return;
            }

            Journal.Note($"Connected: {d.DisplayName}{(d.Firmware is { } f ? $", update {f.UpdateVersionText}" : "")}");
            // Restore the state from before a restart or a change between cable and Bluetooth.
            if (ctx.Profile.Runs != EmulationTarget.None)
            {
                ctx.Profile.Emulation.Target = ctx.Profile.Runs;
                ctx.StartEmulation();
            }
        };
        Devices.ConnectionsChanged += () => ForEach(c => c.FollowConnections());
        Devices.DeviceRemoved += d =>
        {
            DeviceContext? ctx;
            lock (Lock)
            {
                Contexts.Remove(d, out ctx);
            }

            if (Window != null)
            {
                ctx?.Dispose();
                return;
            }

            var battery = d.State.IsFullReport ? $", battery {d.State.BatteryPercent}%" : "";
            Journal.Note($"Disconnected: {d.DisplayName}{battery}{(ctx?.IsIdle == true ? ", was not used" : "")}");
            ctx?.Dispose();
        };
        Devices.Favorite = Settings.Settings.ChosenPad;
        Devices.Chosen += d =>
        {
            Window?.Link.SendOrder(new(OrderKind.Choose, d.Key));
            if (Settings.Settings.ChosenPad == d.Key) return;

            Settings.Settings.ChosenPad = d.Key;
            Settings.Save();
        };
        Devices.Start();
        // Handled by the background process.
        if (Window != null) return;

        ShowDemoPads();
        Games.Start();
        Recordings.Start();

        if (Settings.Settings.Remote.Enabled)
        {
            Task.Run(Remote.Start);
        }

        if (Settings.Settings.Overlay.Enabled)
        {
            Task.Run(Overlay.Start);
        }

        if (Homepage.IsKnown)
        {
            Updates.Start();
        }
    }

    /// <summary>Adds or removes demo controllers to match the settings.</summary>
    public static void ShowDemoPads()
    {
        if (Window != null)
        {
            Window.Link.SendOrder(new(OrderKind.DemoPads));
            return;
        }

        var s = Settings.Settings;
        DemoPadSettings[] wanted = s.DemoPads == DemoPadSettings.Own
            ? [.. s.OwnDemoPads.Take(DemoPad.Max)]
            : [.. DemoPadSettings.Usual.Take(s.DemoPads)];
        Devices.ShowDemos(wanted);
        if (wanted.Length > 0) return;
        // Do not store it in the settings.
        Settings.RemoveProfiles(DemoPad.IsKey);
    }

    public static void Stop()
    {
        if (Window != null)
        {
            Window.End();
            return;
        }

        Updates.Dispose();
        Remote.Dispose();
        Overlay.Stop();
        Games.Dispose();
        Recordings.Dispose();
        List<DeviceContext> all;

        lock (Lock)
        {
            all = [.. Contexts.Values];
            Contexts.Clear();
        }

        foreach (var c in all)
        {
            c.Dispose();
        }

        Devices.Dispose();
        AppPlatform.Current.Dispose();
        Journal.Note("Closed");
        SaveNow();
    }

    /// <summary>Writes all pending changes. Windows gives an app very little time on shutdown.</summary>
    public static void SaveNow()
    {
        History.SaveNow();
        Settings.SaveNow();
        Journal.SaveNow();
    }
}
