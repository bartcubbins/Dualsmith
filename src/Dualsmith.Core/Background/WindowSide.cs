// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Overlay;
using Dualsmith.Core.Remote;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Background;

/// <summary>
/// Connects the window process to the background process, which owns the files, servers and controllers. Must be
/// created before <see cref="AppServices"/> is used.
/// </summary>
internal sealed class WindowSide
{
    // Debounce, since sliders change the settings with every step.
    private const int SaveMs = 40;

    private readonly SettingsSync _sync;
    private readonly Timer _timer;
    private int _isWaiting;
    private string? _selected;
    private long _screenAsked;
    private bool _backgroundStays;

    /// <summary>Null when the app runs as a single process.</summary>
    public static WindowSide? Current { get; private set; }

    public static WindowSide Create(PadLink link) => Current = new WindowSide(link);

    public PadLink Link { get; }
    public SettingsStore Settings { get; }
    public LinkedPhones Phones { get; }
    public LinkedOverlay Overlay { get; }

    private WindowSide(PadLink link)
    {
        Link = link;
        var welcome = link.Welcome!;
        var settings = welcome.Settings.Deserialize(AppJson.Default.AppSettings) ?? throw new InvalidDataException();
        Settings = new SettingsStore(SettingsStore.UsualFolder, settings, welcome.IsNew, Save, Replace);
        _sync = new SettingsSync(Settings.Copy(), Settings.Copy, Settings.Merge, link.Send);
        _timer = new Timer(_ => SaveNow(), null, Timeout.Infinite, Timeout.Infinite);
        Phones = new LinkedPhones(link, settings.Remote);
        Overlay = new LinkedOverlay(link);

        link.BeforeOrder = SaveNow;
        link.SettingsCame += _sync.ApplyPatch;
        link.StateCame += Follow;
        link.HistoryCame += ApplyHistory;
        link.EventCame += OnWindowEvent;
        Journal.Elsewhere = (
            text => link.SendOrder(new(OrderKind.Note, Text: text)),
            () => Task.Run(() => link.SendOrderAndWait(new(OrderKind.Events))).Result?.Text ?? "");
        LightingLayer.Screen = ScreenNow;
        _selected = welcome.State.Selected;
    }

    /// <summary>True while the user is looking at the app and does not need notifications.</summary>
    public bool? IsSeen
    {
        set
        {
            if (value == field) return;

            // Always send the first value.
            field = value;
            Link.SendOrder(new(OrderKind.Seen, Value: value == true ? 1 : 0));
        }
    }

    private void Save()
    {
        if (Interlocked.Exchange(ref _isWaiting, 1) == 0)
        {
            _timer.Change(SaveMs, Timeout.Infinite);
        }
    }

    private void SaveNow()
    {
        Volatile.Write(ref _isWaiting, 0);
        try
        {
            _sync.Flush();
        }
        catch (Exception ex)
        {
            ErrorLog.Once("Sending the settings", ex);
        }
    }

    // The app restarts afterwards.
    private void Replace(AppSettings? settings) => Link.SendOrder(settings == null
        ? new(OrderKind.Reset)
        : new(OrderKind.Replace, Text: JsonSerializer.Serialize(settings, AppJson.Default.AppSettings)));

    private void Follow(BackgroundState now)
    {
        if (now.Selected != _selected)
        {
            // Only if it differs, because a local selection may still be on its way.
            _selected = now.Selected;
            AppServices.Devices.SetFavorite(_selected);
        }

        AppServices.ForEach(ctx => ApplyState(ctx, now));
        Phones.Follow(now.Phones);
        Overlay.Follow(now.Overlay);
    }

    public void InitializeDevice(DeviceContext ctx)
    {
        AppServices.Devices.Favorite = _selected ?? AppServices.Devices.Favorite;
        if (Link.State is { } state)
        {
            ApplyState(ctx, state);
        }
    }

    private static void ApplyState(DeviceContext ctx, BackgroundState state)
    {
        if (state.Pads.FirstOrDefault(p => p.Key == ctx.Device.Key) is { } pad)
        {
            ctx.ApplyState(pad);
        }
    }

    private static void ApplyHistory(HistoryNews news)
    {
        var history = AppServices.History.Get(news.Key);
        history.Battery = news.History.Battery;
        history.Now = news.History.Now;
        history.Sticks = news.History.Sticks;
    }

    private void OnWindowEvent(WindowEvent e)
    {
        switch (e.What)
        {
            case EventKind.Toggle:
                AppServices.RequestApp();
                break;
            case EventKind.Edited when e.Text is { } key:
                AppServices.NotifyEdited(key, e.All);
                break;
            case EventKind.Edited:
                Phones.ApplyState();
                Overlay.SettingsChanged();
                break;
        }
    }

    // Screen capture is expensive, so the background process only runs it while the colour is requested.
    private (byte R, byte G, byte B) ScreenNow()
    {
        const int again = 1000;
        if (Environment.TickCount64 - _screenAsked > again)
        {
            _screenAsked = Environment.TickCount64;
            Link.SendOrder(new(OrderKind.WatchScreen));
        }

        var color = Link.State?.Screen ?? 0;
        return ((byte)(color >> 16), (byte)(color >> 8), (byte)color);
    }

    /// <summary>Asks whether this process may exit to free its memory, once nothing is visible.</summary>
    /// <param name="heard">Number of events that were processed.</param>
    /// <returns>False if something is about to be shown.</returns>
    public async Task<bool> RequestLeave(int heard)
    {
        var answer = await Link.SendOrderAndWait(new(OrderKind.Leave, Value: heard));
        return _backgroundStays = answer is not { Done: false };
    }

    /// <summary>Leaves the background process alone: it is exiting or restarting the app itself.</summary>
    public void DetachBackground() => _backgroundStays = true;

    /// <summary>Quits the app, unless only this process is no longer needed.</summary>
    public void End()
    {
        if (_backgroundStays)
        {
            SaveNow();
        }
        else
        {
            Link.SendOrder(new(OrderKind.Quit));
        }

        Link.Flush();
    }
}

/// <summary>Forwards commands for a controller to the background process.</summary>
internal sealed class LinkedControl(DeviceContext ctx, PadLink link) : IPadControl
{
    private string Key => ctx.Device.Key;

    /// <summary>Sends changed settings to the background process immediately.</summary>
    public void SettingsChanged() => AppServices.Settings.Save();

    public void HidingChanged() => link.SendOrder(new(OrderKind.UseHiding, Key));

    public Task SwitchEmulation(EmulationTarget target)
    {
        if (target != EmulationTarget.None)
        {
            ctx.Profile.Emulation.Target = target;
        }

        ctx.Profile.Runs = target;
        return link.SendOrderAndWait(new(OrderKind.Emulate, Key, Value: (int)target));
    }

    public void StopEmulation() => link.SendOrder(new(OrderKind.StopEmulation, Key));
    public Task SwitchGame(string id) => link.SendOrderAndWait(new(OrderKind.Game, Key, id));

    public void Show(LightPreview light)
    {
        ctx.Lighting.Preview = light;
        link.SendOrder(new(OrderKind.Light, Key, Value: (int)light));
    }

    public void Identify() => link.SendOrder(new(OrderKind.Identify, Key));
    public void ResetLight() => link.SendOrder(new(OrderKind.ResetLight, Key));

    public void TesterChanged()
    {
        var t = ctx.Tester;
        link.SendOrder(new(OrderKind.Tester, Key, Tester: new(
            t.RumbleLeft, t.RumbleRight, t.LeftTrigger, t.RightTrigger, t.MuteLed)));
    }

    public async Task<IDisposable?> PlayMelody(AudioPath path) =>
        await link.SendOrderAndWait(new(OrderKind.Melody, Key, Value: (int)path)) is { Done: true }
            ? new Playing(() => link.SendOrder(new(OrderKind.EndMelody, Key)))
            : null;

    public void Vibrate(bool on) => link.SendOrder(new(on ? OrderKind.Vibrate : OrderKind.EndVibration, Key));

    private sealed class Playing(Action end) : IDisposable
    {
        public void Dispose() => end();
    }
}

/// <summary>Proxy for the remote server in the background process.</summary>
internal sealed class LinkedPhones(PadLink link, RemoteSettings settings) : IRemoteServer
{
    private PhonesState _now = link.State!.Phones;
    private string _seen = "";

    public RemoteServerState State => _now.State;
    public string Error => _now.Error;
    public int ActualPort => _now.Port;
    public string? ShownCode => _now.Code;
    public event Action? Changed;

    /// <summary>Never raised here: the change arrives with the settings of the background process.</summary>
    public event Action<IRemotePad>? Edited { add { } remove { } }

    public (string Id, string Name)[] Connected =>
        [.. settings.Phones.Where(p => IsConnected(p.Id)).Select(p => (p.Id, p.Name))];

    public bool IsConnected(string phoneId) => _now.Connected.Contains(phoneId);

    public void Follow(PhonesState now)
    {
        _now = now;
        var seen = $"{now with { Connected = [] }} {string.Join(' ', now.Connected)}";
        if (seen == _seen) return;

        _seen = seen;
        ApplyState();
    }

    public void ApplyState() => Changed?.Invoke();
    public void Start() => link.SendOrder(new(OrderKind.StartPhones));
    public void Stop() => link.SendOrder(new(OrderKind.StopPhones));
    public void StartPairing() => link.SendOrder(new(OrderKind.StartPairing));
    public void StopPairing() => link.SendOrder(new(OrderKind.StopPairing));
    public void RemovePhone(string phoneId) => link.SendOrder(new(OrderKind.ForgetPhone, Text: phoneId));

    public void Dispose()
    {
    }
}

/// <summary>Proxy for the overlay server in the background process.</summary>
internal sealed class LinkedOverlay(PadLink link) : IOverlayServer
{
    private OverlayState _now = link.State!.Overlay;

    public string Address => _now.Address;
    public int Viewers => _now.Viewers;
    public RemoteServerState State => _now.State;
    public string Error => _now.Error;
    public event Action? Changed;

    public void Follow(OverlayState now)
    {
        if (now == _now) return;

        _now = now;
        SettingsChanged();
    }

    public void SettingsChanged() => Changed?.Invoke();
    public void Start() => link.SendOrder(new(OrderKind.StartOverlay));
    public void Stop() => link.SendOrder(new(OrderKind.StopOverlay));
}
