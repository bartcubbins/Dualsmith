// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Hid;
using Dualsmith.Core.Settings;

namespace Dualsmith.ViewModels;

/// <summary>An entry of the custom list of demo controllers.</summary>
public sealed class DemoPadRow : SettingsGroup
{
    public static readonly (bool, string)[] Connections = [(false, "USB"), (true, "Bluetooth")];

    public static readonly (string, string)[] Colors = [.. BodyColor.All.Select(c => (c.Code, c.Name))];

    public int Index { get; }
    public string Title => Loc.F("settings.DemoPadNumber", Index + 1);
    public string RemoveText => Loc.F("games.Forget", Title);
    public Setting<bool> IsBluetooth { get; }
    public Setting<string> Color { get; }
    public Setting<double> Battery { get; }
    public Setting<bool> IsCharging { get; }
    public Setting<bool> Moves { get; }
    public Setting<double> Drift { get; }

    /// <param name="connect">Called when the demo controller has to reconnect.</param>
    public DemoPadRow(int index, DemoPadSettings s, Action save, Action connect) : base(save)
    {
        Index = index;
        IsBluetooth = Edit(() => s.IsBluetooth, v => { s.IsBluetooth = v; connect(); });
        Color = Edit(() => s.Color, v => { s.Color = v; connect(); });
        Battery = Edit(() => s.Battery / 100.0, v => s.Battery = (int)Math.Round(v * 100));
        IsCharging = Edit(() => s.IsCharging, v => s.IsCharging = v);
        Moves = Edit(() => s.Moves, v => s.Moves = v);
        Drift = Edit(() => s.Drift, v => s.Drift = v);
    }
}

public sealed class SettingsViewModel : SettingsGroup
{
    public static readonly (string, string)[] Languages = [("auto", "settings.SameAsWindows"), .. Loc.Languages];

    public static readonly (string, string)[] Themes =
    [
        ("Default", "settings.SameAsWindows"), ("Light", "settings.Light"), ("Dark", "settings.Dark")
    ];

    public const string Acrylic = "acrylic", Mica = "mica";
    public static readonly (string, string)[] Backdrops = [(Acrylic, "settings.Acrylic"), (Mica, "settings.Mica")];

    public static readonly (string, string)[] NavLooks =
    [
        (NavSigns.Lines, "settings.NavLines"), (NavSigns.Duotone, "settings.NavDuotone"),
        (NavSigns.Symbols, "settings.NavSymbols"),
        (NavSigns.Solid, "settings.NavSolid"),
        (NavSigns.Filled, "settings.NavFilled"), (NavSigns.DarkButtons, "settings.NavDarkButtons"),
        (NavSigns.Buttons, "settings.NavButtons"),
    ];

    public static readonly (NoticeTone, string)[] NoticeTones =
    [
        (NoticeTone.Own, "Dualsmith"), (NoticeTone.System, "settings.SystemSound")
    ];

    public static readonly (NoticeCorner, string)[] NoticeCorners =
    [
        (NoticeCorner.BottomRight, "settings.BottomRight"), (NoticeCorner.BottomLeft, "settings.BottomLeft"),
        (NoticeCorner.TopRight, "settings.TopRight"), (NoticeCorner.TopLeft, "settings.TopLeft")
    ];

    public static readonly (NoticeWay, string)[] NoticeWays =
    [
        (NoticeWay.Side, "settings.FromTheSide"), (NoticeWay.Edge, "settings.FromBelowOrAbove")
    ];

    public static readonly (int, string)[] FrameRates =
        [
            (0, "settings.SameAsTheMonitor"), (30, "30 FPS"), (60, "60 FPS"), (120, "120 FPS"), (144, "144 FPS"),
            (165, "165 FPS"), (240, "240 FPS")
        ];

    public static readonly (int, string)[] DemoCounts =
    [
        (0, "settings.NoDemoPads"), (1, "settings.OneDemoPad"), (2, "settings.TwoDemoPads"),
        (DemoPadSettings.Own, "settings.OwnDemoPads")
    ];

    public static readonly (UpdateInterval, string)[] UpdateTimes =
    [
        (UpdateInterval.Daily, "settings.EveryDay"), (UpdateInterval.Weekly, "settings.EveryWeek"),
        (UpdateInterval.Monthly, "settings.EveryMonth"), (UpdateInterval.Never, "settings.Never")
    ];

    /// <summary>Not cached, because the texts depend on the language.</summary>
    public static (int, string)[] IdleTimes =>
        [(0, "settings.Never"), .. new[] { 5, 10, 15, 30, 60 }.Select(m => (m, Loc.F("settings.Minutes", m)))];

    public Setting<string> Language { get; }
    public Setting<string> Theme { get; }
    public Setting<string> Backdrop { get; }
    public Setting<double> AcrylicClarity { get; }
    public bool HasAcrylic => !SimpleMode.Value && Backdrop.Value != Mica;
    public Setting<string> NavLook { get; }
    public Setting<bool> Snow { get; }
    public Setting<int> FrameRate { get; }
    public Setting<bool> StartInTray { get; }
    public Setting<bool> CloseToTray { get; }
    public Setting<bool> SimpleMode { get; }
    public Setting<int> IdleMinutes { get; }
    /// <summary>Master switch, on if any notification is enabled.</summary>
    public Setting<bool> Notifications { get; }
    public Setting<bool> NotifyConnection { get; }
    public Setting<bool> NotifyBattery { get; }
    public Setting<bool> NotifyGames { get; }
    public Setting<bool> NotifyPhones { get; }
    public Setting<bool> NotifyMicrophone { get; }
    public Setting<bool> NotifySound { get; }
    public Setting<NoticeTone> NoticesSound { get; }
    public Setting<NoticeCorner> NoticesAt { get; }
    public Setting<NoticeWay> NoticesFrom { get; }
    public Setting<bool> PadControlsApp { get; }
    public Setting<bool> PsOpensApp { get; }
    public Setting<int> DemoPads { get; }
    public bool HasOwnDemoPads => DemoPads.Value == DemoPadSettings.Own;

    /// <summary>Custom list. Recreated when an entry is added or removed.</summary>
    public DemoPadRow[] OwnDemoPads => HasOwnDemoPads
        ? [.. _s.OwnDemoPads.Select((p, i) => new DemoPadRow(i, p, _save, _applyDemoPads))]
        : [];

    public bool CanAddDemoPad => HasOwnDemoPads && _s.OwnDemoPads.Count < DemoPad.Max;

    private readonly AppSettings _s;
    private readonly Action _save, _applyDemoPads;

    public Setting<UpdateInterval> UpdatesEvery { get; }

    /// <summary>Stored by Windows, not in the settings file.</summary>
    public Setting<bool> StartWithWindows { get; } = new(
        () => AppPlatform.Current.StartsWithSystem, on => AppPlatform.Current.StartsWithSystem = on);

    public SettingsViewModel(
        AppSettings s,
        Action save,
        Action applyLanguage,
        Action<string> applyTheme,
        Action applyBackdrop,
        Action applyNavLook,
        Action applySimpleMode,
        Action applyDemoPads) : base(save)
    {
        (_s, _save, _applyDemoPads) = (s, save, applyDemoPads);
        Language = Edit(() => s.Language, v => { s.Language = v; applyLanguage(); });
        Theme = Edit(() => s.Theme, v => { s.Theme = v; applyTheme(v); });
        Backdrop = Edit(() => s.Backdrop, v => { s.Backdrop = v; applyBackdrop(); });
        AcrylicClarity = Edit(() => s.AcrylicClarity, v => { s.AcrylicClarity = v; applyBackdrop(); });
        NavLook = Edit(() => s.NavLook, v => { s.NavLook = v; applyNavLook(); });
        Snow = Edit(() => s.Snow, v => s.Snow = v);
        FrameRate = Edit(() => s.PadFps, v => s.PadFps = v);
        StartInTray = Edit(() => s.StartInTray, v => s.StartInTray = v);
        CloseToTray = Edit(() => s.CloseToTray, v => s.CloseToTray = v);
        SimpleMode = Edit(() => s.SimpleMode, v => { s.SimpleMode = v; applySimpleMode(); });
        IdleMinutes = Edit(() => s.IdleMinutes, v => s.IdleMinutes = v);
        Notifications = Edit(() => s.Notifies, v => s.Notifies = v);
        NotifyConnection = Edit(() => s.NotifyConnection, v => s.NotifyConnection = v);
        NotifyBattery = Edit(() => s.NotifyBattery, v => s.NotifyBattery = v);
        NotifyGames = Edit(() => s.NotifyGames, v => s.NotifyGames = v);
        NotifyPhones = Edit(() => s.NotifyPhones, v => s.NotifyPhones = v);
        NotifyMicrophone = Edit(() => s.NotifyMicrophone, v => s.NotifyMicrophone = v);
        NotifySound = Edit(() => s.NotifySound, v => s.NotifySound = v);
        NoticesSound = Edit(() => s.NoticeTone, v => s.NoticeTone = v);
        NoticesAt = Edit(() => s.NoticeCorner, v => s.NoticeCorner = v);
        NoticesFrom = Edit(() => s.NoticeWay, v => s.NoticeWay = v);
        PadControlsApp = Edit(() => s.PadControlsApp, v => s.PadControlsApp = v);
        PsOpensApp = Edit(() => s.PsOpensApp, v => s.PsOpensApp = v);
        UpdatesEvery = Edit(() => s.UpdatesEvery, v => s.UpdatesEvery = v);
        DemoPads = Edit(() => s.DemoPads, v =>
        {
            // The list starts with the existing entry.
            if (v == DemoPadSettings.Own && s.OwnDemoPads.Count == 0)
            {
                s.OwnDemoPads = [.. DemoPadSettings.Usual.Take(Math.Max(s.DemoPads, 1)).Select(p => p.Copy())];
            }

            s.DemoPads = v;
            applyDemoPads();
        });
    }

    public void AddDemoPad()
    {
        if (!CanAddDemoPad) return;

        // Cycle through the default colours, so that they differ.
        var usual = DemoPadSettings.Usual[_s.OwnDemoPads.Count % DemoPadSettings.Usual.Length];
        SaveDemoPads([.. _s.OwnDemoPads, usual.Copy()]);
    }

    public void RemoveDemoPad(int index) => SaveDemoPads([.. _s.OwnDemoPads.Where((_, i) => i != index)]);

    private void SaveDemoPads(List<DemoPadSettings> pads)
    {
        _s.OwnDemoPads = pads;
        _applyDemoPads();
        Changed();
    }
}
