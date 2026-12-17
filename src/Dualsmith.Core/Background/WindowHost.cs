// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Background;

/// <summary>
/// Serves the window process: exposes the state of <see cref="AppServices"/> and executes its commands.
/// </summary>
/// <param name="launch">See <see cref="PadServer"/>.</param>
/// <param name="hasTray">Whether the desktop displays the tray icon.</param>
internal sealed class WindowHost(
    Action<bool, int> launch, Func<bool> hasTray, Action accessChanged, Action quit, Action restart)
    : IWindowHost, IDisposable
{
    private const int WatchMs = 2500;

    private readonly ConcurrentDictionary<string, IDisposable> _melodies = [];
    // Undone when the window exits.
    private readonly ConcurrentDictionary<(OrderKind What, string Pad), bool> _left = [];
    private readonly Lock _servers = new();
    private Task _serverWork = Task.CompletedTask;
    private long _screenWanted = -WatchMs;
    private bool _wasThere;

    private PadServer? _server;

    /// <summary>The window or its popup is visible. Also true while it is starting.</summary>
    public bool IsSeen { get; private set; }

    /// <summary>
    /// Whether the window found the graphics to be slow, null before the first one. Cached, because checking takes time
    /// and would load the graphics driver into this process.
    /// </summary>
    public bool? DrawsSlowly { get; private set; }

    private void Launch(bool isSeen, int number)
    {
        IsSeen = isSeen;
        launch(isSeen, number);
    }

    /// <summary>Call after <see cref="AppServices.Start"/>. Throws if the socket cannot be created.</summary>
    public void Start()
    {
        _server = new PadServer(
            () => AppServices.Devices.All, Path.Combine(AppServices.Settings.Folder, Link.Socket), this, Launch);
        AppServices.Devices.ConnectionsChanged += _server.Refresh;
        AppServices.AppRequested += () => Notify(new(EventKind.Toggle));
        AppServices.Edited += (ctx, all) => _server.NotifyIfOpen(new(EventKind.Edited, ctx.Device.Key, all));
        AppServices.Remote.Edited += pad => AppServices.ForEach(ctx =>
        {
            if (ctx.Profile == pad.Profile)
            {
                _server.NotifyIfOpen(new(EventKind.Edited, ctx.Device.Key));
            }
        });
        AppServices.Remote.Changed += NotifyServersEdited;
        AppServices.Overlay.Changed += NotifyServersEdited;
        _server.Start();
    }

    private void NotifyServersEdited() => _server?.NotifyIfOpen(new(EventKind.Edited));

    public void Notify(WindowEvent e) => _server?.Notify(e);
    public void NotifyIfOpen(WindowEvent e) => _server?.NotifyIfOpen(e);

    public void OnLaunchEnded(int number)
    {
        if (_server?.OnLaunchEnded(number) == true)
        {
            IsSeen = false;
        }
    }

    public Task EndWindow() => _server?.End() ?? Task.CompletedTask;
    public void Dispose() => _server?.Dispose();

    /// <summary>True for the first window, which shows the welcome dialog.</summary>
    public bool IsNew => AppServices.Settings.IsNew && !_wasThere;

    public long SettingsMark => AppServices.Settings.Mark;
    public JsonObject Settings => AppServices.Settings.Copy();

    public void Merge(JsonObject patch)
    {
        AppServices.Settings.Merge(patch);
        AppServices.Settings.Save();
        AppServices.ForEach(ctx => ctx.Control.SettingsChanged());
    }

    public BackgroundState State
    {
        get
        {
            List<PadState> pads = [];
            var usesScreen = Environment.TickCount64 - Volatile.Read(ref _screenWanted) < WatchMs;
            AppServices.ForEach(ctx =>
            {
                pads.Add(ctx.State);
                usesScreen |= LightEffects.UsesScreen(ctx.Profile.Lighting.Mode);
            });
            var (r, g, b) = usesScreen && LightingLayer.Screen is { } screen ? screen() : default;
            var phones = AppServices.Remote;
            var overlay = AppServices.Overlay;

            return new(
                [.. pads],
                new(
                    phones.State, phones.Error, phones.ActualPort, phones.ShownCode,
                    [.. phones.Connected.Select(p => p.Id)]),
                new(overlay.Address, overlay.Viewers, overlay.State, overlay.Error),
                AppServices.Selected?.Device.Key,
                AppServices.Devices.Problem,
                r << 16 | g << 8 | b,
                hasTray());
        }
    }

    public IReadOnlyList<HistoryNews> Histories
    {
        get
        {
            List<HistoryNews> all = [];
            AppServices.ForEach(ctx => all.Add(new(ctx.Device.Key, ctx.History)));
            return all;
        }
    }

    private static DeviceContext? Find(string key)
    {
        DeviceContext? found = null;
        AppServices.ForEach(ctx => found = ctx.Device.Key == key ? ctx : found);
        return found;
    }

    public async Task<PadAnswer> Execute(WindowOrder order)
    {
        var isYes = order.Value != 0;
        string? text = null;
        switch (order.What)
        {
            case OrderKind.HasPad: AppServices.AppHasPad = isYes; break;
            case OrderKind.Seen: IsSeen = isYes; break;
            case OrderKind.DemoPads: _ = Task.Run(AppServices.ShowDemoPads); break;
            case OrderKind.Reset: AppServices.Settings.Replace(null); break;
            case OrderKind.Replace:
                AppServices.Settings.Replace(JsonSerializer.Deserialize(order.Text, AppJson.Default.AppSettings));
                break;
            case OrderKind.AccessChanged: accessChanged(); break;
            case OrderKind.WatchScreen: Volatile.Write(ref _screenWanted, Environment.TickCount64); break;
            case OrderKind.Drawing: DrawsSlowly = isYes; break;
            case OrderKind.Note: Journal.Note(order.Text); break;
            case OrderKind.Events: text = Journal.ReadTail(); break;
            case OrderKind.Quit: quit(); break;
            case OrderKind.Restart: restart(); break;

            case OrderKind.DriverChanges: AppServices.IsDriverChanging = isYes; break;
            case OrderKind.FreeDriver: await Task.Run(AppServices.StopEmulation); break;
            case OrderKind.UnhideAll: await Task.Run(AppServices.UnhideAll); break;

            case OrderKind.StartPhones: QueueServerWork(AppServices.Remote.Start); break;
            case OrderKind.StopPhones: QueueServerWork(AppServices.Remote.Stop); break;
            case OrderKind.StartPairing: AppServices.Remote.StartPairing(); break;
            case OrderKind.StopPairing: AppServices.Remote.StopPairing(); break;
            case OrderKind.ForgetPhone: AppServices.Remote.RemovePhone(order.Text); break;
            case OrderKind.StartOverlay: QueueServerWork(AppServices.Overlay.Start); break;
            case OrderKind.StopOverlay: QueueServerWork(AppServices.Overlay.Stop); break;

            default: return new(order.Id, Find(order.Pad) is { } ctx && await Execute(order, ctx));
        }

        return new(order.Id, true, Text: text);
    }

    // Orders run one after another, because starting may take a moment and on/off must stay in order.
    private void QueueServerWork(Action work)
    {
        lock (_servers)
        {
            _serverWork = _serverWork.ContinueWith(_ => work(), TaskScheduler.Default);
        }
    }

    private async Task<bool> Execute(WindowOrder order, DeviceContext ctx)
    {
        var control = ctx.Control;
        switch (order.What)
        {
            case OrderKind.Choose: AppServices.Devices.Choose(ctx.Device); break;
            case OrderKind.UseHiding: control.HidingChanged(); break;
            case OrderKind.Emulate: await control.SwitchEmulation((EmulationTarget)order.Value); break;
            case OrderKind.StopEmulation: _ = Task.Run(control.StopEmulation); break;
            case OrderKind.Game: await control.SwitchGame(order.Text); break;
            case OrderKind.Identify: control.Identify(); break;
            case OrderKind.ResetLight: control.ResetLight(); break;
            case OrderKind.Light:
                control.Show((LightPreview)order.Value);
                SaveServerState(order, order.Value != (int)LightPreview.None);
                break;
            case OrderKind.Tester when order.Tester is { } t:
                Try(ctx, t);
                SaveServerState(order, t != new TesterValues(null, null, null, null, null));
                break;
            case OrderKind.Melody:
                EndMelody(order.Pad);
                if (await control.PlayMelody((AudioPath)order.Value) is not { } melody) return false;

                _melodies[order.Pad] = melody;
                SaveServerState(order, true);
                break;
            case OrderKind.EndMelody:
                EndMelody(order.Pad);
                _left.TryRemove((OrderKind.Melody, order.Pad), out _);
                break;
            case OrderKind.Vibrate:
                control.Vibrate(true);
                SaveServerState(order, true);
                break;
            case OrderKind.EndVibration:
                control.Vibrate(false);
                _left.TryRemove((OrderKind.Vibrate, order.Pad), out _);
                break;
            case OrderKind.MeasureGyro:
                ctx.Gyro.Start();
                SaveServerState(order, true);
                break;
            case OrderKind.CancelGyro:
                ctx.Gyro.Cancel();
                _left.TryRemove((OrderKind.MeasureGyro, order.Pad), out _);
                break;
            default: return false;
        }

        return true;
    }

    private static void Try(DeviceContext ctx, TesterValues t)
    {
        var layer = ctx.Tester;
        (layer.RumbleLeft, layer.RumbleRight) = (t.Left, t.Right);
        (layer.LeftTrigger, layer.RightTrigger, layer.MuteLed) = (t.LeftTrigger, t.RightTrigger, t.MuteLed);
        ctx.Control.TesterChanged();
    }

    private void EndMelody(string pad)
    {
        if (_melodies.TryRemove(pad, out var melody))
        {
            melody.Dispose();
        }
    }

    private void SaveServerState(WindowOrder order, bool isOn)
    {
        if (isOn)
        {
            _left[(order.What, order.Pad)] = true;
        }
        else
        {
            _left.TryRemove((order.What, order.Pad), out _);
        }
    }

    /// <summary>The window may have crashed during a test, so stop anything that only it could stop.</summary>
    public void OnWindowClosed()
    {
        _wasThere = true;
        IsSeen = false;
        AppServices.AppHasPad = false;
        AppServices.IsDriverChanging = false;
        AppServices.Remote.StopPairing();

        foreach (var (what, pad) in _left.Keys)
        {
            _left.TryRemove((what, pad), out _);
            if (Find(pad) is not { } ctx) continue;

            switch (what)
            {
                case OrderKind.Light: ctx.Control.Show(LightPreview.None); break;
                case OrderKind.Tester: Try(ctx, new(null, null, null, null, null)); break;
                case OrderKind.Vibrate: ctx.Control.Vibrate(false); break;
                case OrderKind.MeasureGyro when ctx.Gyro.State == GyroMeasuring.Running:
                    ctx.Gyro.Cancel();
                    break;
            }
        }

        foreach (var pad in _melodies.Keys)
        {
            EndMelody(pad);
        }
    }
}
