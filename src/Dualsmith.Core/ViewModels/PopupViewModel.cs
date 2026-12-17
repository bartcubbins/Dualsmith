// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.DualSense;

namespace Dualsmith.ViewModels;

/// <summary>A controller in the tray popup with its state and most used settings.</summary>
public sealed class PopupViewModel : ObservableObject
{
    private readonly DeviceContext _ctx;
    // Profile whose settings are displayed.
    private string _profile;

    public GamesViewModel Profiles { get; }
    public EmulationViewModel Emulation { get; }
    public LightingViewModel Lighting { get; }
    public TrackpadViewModel Trackpad { get; }

    /// <summary>Something was changed here, so open pages have to refresh.</summary>
    public bool HasEdits { get; private set; }

    /// <summary>Also true if only another controller has profiles, to keep the popup the same size.</summary>
    public bool ShowsProfiles { get; }

    public bool IsBluetooth => _ctx.Device.IsBluetooth;
    public string ConnectionName => IsBluetooth ? "Bluetooth" : "USB";
    public string ConnectionGlyph => IsBluetooth ? "\uE702" : "\uE88E";

    public string Name { get; private set => SetProperty(ref field, value); } = "";
    public bool HasOthers { get; private set => SetProperty(ref field, value); }
    public LinkQuality Link { get; private set => SetProperty(ref field, value); }
    /// <summary>Connected by both cable and Bluetooth.</summary>
    public bool AlsoBluetooth { get; private set => SetProperty(ref field, value); }
    public bool HasBattery { get; private set => SetProperty(ref field, value); }
    public string Battery { get; private set => SetProperty(ref field, value); } = "";
    public BatteryLook BatteryLook { get; private set => SetProperty(ref field, value); }
    public int BatteryPercent { get; private set => SetProperty(ref field, value); }

    internal PopupViewModel(DeviceContext ctx, bool showsProfiles)
    {
        _ctx = ctx;
        _profile = ctx.Profile.ActiveGame;
        ShowsProfiles = showsProfiles;
        Profiles = ctx.CreateGames(Save);
        Emulation = ctx.CreateEmulation(Save);
        Lighting = ctx.CreateLighting(Save);
        Trackpad = new TrackpadViewModel(ctx.Profile.Trackpad, Save);
        Emulation.PropertyChanged += (_, e) => HasEdits |= e.PropertyName == nameof(Emulation.IsSwitching);
    }

    private void Save()
    {
        AppServices.Settings.Save();
        HasEdits = true;
    }

    // Both ways of turning it off wait for the controller.
    public void TurnOff() => Task.Run(_ctx.Device.DisconnectBluetooth);

    public void DisconnectSpare()
    {
        if (AppServices.Devices.SpareBluetooth(_ctx.Device) is { } spare)
        {
            Task.Run(spare.DisconnectBluetooth);
        }
    }

    public void Find() => _ctx.Control.Identify();

    public void Update(bool hasOthers)
    {
        var s = _ctx.Device.State;
        Name = AppServices.GetPlainName(_ctx.Device);
        HasOthers = hasOthers;
        AlsoBluetooth = AppServices.Devices.SpareBluetooth(_ctx.Device) != null;
        Link = _ctx.Device.Link;
        HasBattery = s.IsFullReport;
        Battery = ViewModels.Battery.Text(s);
        BatteryLook = ViewModels.Battery.GetLook(s);
        BatteryPercent = s.BatteryPercent;
        Emulation.Update(_ctx.Running, _ctx.EmulationError);
        Profiles.Update();
        if (_profile == _ctx.Profile.ActiveGame) return;

        // Settings differ between profiles.
        _profile = _ctx.Profile.ActiveGame;
        Emulation.Refresh();
        Lighting.Refresh();
        Trackpad.Refresh();
    }
}
