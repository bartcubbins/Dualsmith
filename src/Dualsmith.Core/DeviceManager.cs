// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using System.Diagnostics;
using Dualsmith.Core.Background;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Hid;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core;

/// <summary>
/// Discovers DualSense controllers (USB and Bluetooth) and owns their <see cref="DualSenseDevice"/> instances.
/// Events are raised on background threads.
/// </summary>
public sealed class DeviceManager : IDisposable
{
    private readonly IPadSearch _search =
        WindowSide.Current?.Link ?? AppPlatform.Current.SearchPads();
    private readonly object _lock = new();
    private readonly Dictionary<string, DualSenseDevice> _devices = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _announceLock = new();
    private readonly List<DualSenseDevice> _active = [];

    public event Action<DualSenseDevice>? DeviceAdded;
    public event Action<DualSenseDevice>? DeviceRemoved;
    /// <summary>Also raised for connections that are not in use.</summary>
    public event Action? ConnectionsChanged;
    /// <summary>The user selected a controller. Not raised for automatic selection.</summary>
    public event Action<DualSenseDevice>? Chosen;

    /// <summary>User-facing error if a connected controller could not be opened.</summary>
    public string? Problem { get => WindowSide.Current?.Link.State?.Problem ?? field; private set; }

    public DeviceManager()
    {
        _search.Found += OnFound;
        _search.Lost += OnLost;
    }

    /// <summary>One entry per physical controller, even if it is connected by both cable and Bluetooth.</summary>
    public IReadOnlyList<DualSenseDevice> Devices
    {
        get { lock (_lock) return _active.ToList(); }
    }

    /// <summary>All connections, including unused ones.</summary>
    public IReadOnlyList<DualSenseDevice> All
    {
        get { lock (_lock) return [.. _devices.Values]; }
    }

    /// <summary>Unused Bluetooth connection of a controller that is also connected by cable.</summary>
    public DualSenseDevice? SpareBluetooth(DualSenseDevice? device)
    {
        lock (_lock)
        {
            return FindSpare(_devices.Values, device, d => d.Key, d => d.IsBluetooth);
        }
    }

    /// <summary>
    /// Device ids that <see cref="IPadHiding"/> needs to hide this controller. Empty for demo controllers.
    /// </summary>
    public IReadOnlyList<string> Connections(DualSenseDevice device)
    {
        if (device.IsDemo) return [];

        return SpareBluetooth(device) is { } spare ? [device.InstanceId, spare.InstanceId] : [device.InstanceId];
    }

    public static T? FindSpare<T>(
        IEnumerable<T> all, T? used, Func<T, string> key, Func<T, bool> bluetooth) where T : class =>
        used == null || bluetooth(used) ? null : all.FirstOrDefault(d => bluetooth(d) && key(d) == key(used));

    public DualSenseDevice? Selected { get; private set; }

    /// <summary>Key of the controller the user selected last, kept across restarts.</summary>
    public string? Favorite { get; set; }

    /// <summary>Applies the selection made in the other process.</summary>
    internal void SetFavorite(string? key)
    {
        Favorite = key ?? Favorite;
        if (Devices.FirstOrDefault(d => d.Key == key) is { } device)
        {
            Selected = device;
        }
    }

    public void Choose(DualSenseDevice device)
    {
        Selected = device;
        Favorite = device.Key;
        Chosen?.Invoke(device);
    }

    /// <summary>
    /// Decides which controller to select after a change. The user's choice wins as soon as it connects, otherwise the
    /// current selection is kept.
    /// </summary>
    public static T? Select<T>(
        IReadOnlyList<T> all, IReadOnlyList<T> added, T? now, string? favorite, Func<T, string> key) where T : class
    {
        if (added.FirstOrDefault(d => key(d) == favorite) is { } chosen) return chosen;
        if (now == null) return all.Count > 0 ? all[0] : null;
        // The same controller may have changed between cable and Bluetooth.
        return all.Contains(now) ? now : all.FirstOrDefault(d => key(d) == key(now)) ?? all.FirstOrDefault();
    }

    /// <summary>With DUALSMITH_DEMO_ONLY=1 only demo controllers are used and real ones are ignored.</summary>
    public void Start()
    {
        if (WindowSide.Current == null && Environment.GetEnvironmentVariable("DUALSMITH_DEMO_ONLY") == "1") return;

        _search.Start();
    }

    private async void OnFound(FoundPad found)
    {
        lock (_lock)
        {
            if (_devices.ContainsKey(found.Path) || !_pending.Add(found.Path)) return;
        }

        try
        {
            if (await OpenAsync(found) is not { } device) return;

            Problem = null;
            if (device is { IsDemo: false, Pairing.IsVirtual: true })
            {
                // Skip our own virtual controller, which would cause a loop.
                device.Dispose();
                return;
            }

            Add(found, device);
        }
        catch (Exception ex)
        {
            // The method is not awaited, so an exception would crash the app.
            ErrorLog.Once("Connecting", ex);
        }
        finally
        {
            lock (_lock)
            {
                _pending.Remove(found.Path);
            }
        }
    }

    // Bluetooth controllers sometimes need a moment before they can be opened. Returns null on failure and sets
    // Problem.
    private async Task<DualSenseDevice?> OpenAsync(FoundPad found)
    {
        Exception? last = null;
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (await Task.Run(found.Open) is not { } hid) return null;

                return await Task.Run(() => CreateDevice(hid));
            }
            catch (Exception ex)
            {
                last = ex;
            }

            await Task.Delay(400);
        }

        var error = last as Win32Exception;
        // Already disconnected.
        if (error != null && _search.IsGone(error)) return null;

        ErrorLog.Once("Opening the controller", last!);
        var reason = error != null ? new Win32Exception(error.NativeErrorCode).Message : last!.Message;
        Problem = Loc.F("app.CouldNotOpenTheController", reason);

        return null;
    }

    private static DualSenseDevice CreateDevice(IHidDevice hid)
    {
        try
        {
            return new DualSenseDevice(hid);
        }
        catch
        {
            // Reopened by the next attempt.
            hid.Dispose();
            throw;
        }
    }

    private void Add(FoundPad found, DualSenseDevice device)
    {
        device.InstanceId = found.InstanceId;
        device.ContainerId = found.Container;
        device.Disconnected += d => Remove(d.Path);

        lock (_lock)
        {
            _devices[found.Path] = device;
        }

        Debug.WriteLine($"DualSense connected: {device.DisplayName} {found.Path}");
        UpdateActive();

        if (device.HasGone)
        {
            // Too early for any subscribers.
            Remove(found.Path);
        }
    }

    private readonly Dictionary<string, DemoPad> _demos = [];

    /// <summary>Connects the given demo controllers and removes all others.</summary>
    public void ShowDemos(IReadOnlyList<DemoPadSettings> wanted)
    {
        // Settings can change while controllers are being added.
        lock (_demos)
        {
            for (var i = 0; i < DemoPad.Max; i++)
            {
                var path = DemoPad.GetPath(i);
                var how = i < wanted.Count ? wanted[i] : null;

                if (_demos.TryGetValue(path, out var now))
                {
                    if (how != null && now.Fits(how)) continue;

                    _demos.Remove(path);
                    Remove(path);
                }

                if (how == null) continue;

                var pad = new DualSenseDevice(_demos[path] = new DemoPad(i, how));
                lock (_lock)
                {
                    _devices[path] = pad;
                }

                UpdateActive();
            }
        }
    }

    private void OnLost(string path)
    {
        Problem = null;
        Remove(path);
    }

    private void Remove(string id)
    {
        DualSenseDevice? dev;
        lock (_lock)
        {
            if (!_devices.Remove(id, out dev)) return;
        }

        Debug.WriteLine($"DualSense removed: {id}");
        UpdateActive();
        dev.Dispose();
    }

    /// <summary>Picks one connection per controller, preferring the cable.</summary>
    public static List<T> PickActive<T>(IEnumerable<T> all, Func<T, string> key, Func<T, bool> bluetooth) =>
        all.GroupBy(key).Select(g => g.OrderBy(bluetooth).First()).ToList();

    // An exception for one controller must not affect the others.
    private static void RaiseOnUi(Action tell)
    {
        try
        {
            tell();
        }
        catch (Exception ex)
        {
            ErrorLog.Once("Controllers", ex);
        }
    }

    private void UpdateActive()
    {
        lock (_announceLock)
        {
            List<DualSenseDevice> added, removed;
            lock (_lock)
            {
                var wanted = PickActive(_devices.Values, d => d.Key, d => d.IsBluetooth);
                removed = _active.Except(wanted).ToList();
                added = wanted.Except(_active).ToList();
                _active.RemoveAll(removed.Contains);
            }

            foreach (var d in removed)
            {
                d.OutputEnabled = false;
                RaiseOnUi(() => DeviceRemoved?.Invoke(d));
            }

            foreach (var d in added)
            {
                RaiseOnUi(() => DeviceAdded?.Invoke(d));
                d.OutputEnabled = true;

                lock (_lock)
                {
                    _active.Add(d);
                }
            }

            Selected = Select(Devices, added, Selected, Favorite, d => d.Key);
            RaiseOnUi(() => ConnectionsChanged?.Invoke());
        }
    }

    public void Dispose()
    {
        _search.Dispose();
        List<DualSenseDevice> all;

        lock (_lock)
        {
            all = [.. _devices.Values];
        }

        foreach (var d in all)
        {
            d.Dispose();
        }
    }
}
