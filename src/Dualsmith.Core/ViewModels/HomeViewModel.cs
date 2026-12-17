// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;

namespace Dualsmith.ViewModels;

/// <summary>A tip that is only shown while its condition holds.</summary>
/// <param name="page">Page with the related settings.</param>
public sealed class HomeTip(string text, string? page = null) : ObservableObject
{
    // Tips closed by the user. They are shown again after a restart.
    private static readonly HashSet<string> Closed = [];

    public string Text => text;
    public string? Page => page;
    public bool IsOpen { get; private set => SetProperty(ref field, value); }

    public void Show(bool needed) => IsOpen = needed && !Closed.Contains(text);

    public void Close()
    {
        Closed.Add(text);
        IsOpen = false;
    }
}

/// <summary>Controller status and tips for the home page.</summary>
public sealed class HomeViewModel(DeviceProfile profile, Setting<bool> knowsMenu, Func<double>? clock = null)
    : ObservableObject
{
    /// <summary>Data that is not part of the profile or the input.</summary>
    public readonly record struct Facts(
        string Name,
        EmulationTarget Emulation,
        string EmulationName,
        bool IsBluetooth,
        bool AlsoBluetooth,
        bool SoundPlays,
        LightSource Light,
        string Skin,
        LinkQuality Link = LinkQuality.None);

    private readonly Func<double> _clock = clock ?? (() => Environment.TickCount64 / 1000.0);
    private readonly StickRest _left = new(), _right = new();

    public HomeTip LowBattery { get; } = new("home.TheBatteryIsLow");
    public HomeTip TwoControllers { get; } = new("home.GamesSeeTwoControllers", "emulation");
    public HomeTip Drift { get; } = new("home.AStickRestsOffCenter", "calibration");

    /// <summary>The user has not clicked a part of the controller yet.</summary>
    public bool NeedsHint => !knowsMenu.Value;

    /// <summary>Caption of the easter egg, see <see cref="PadSecrets.Text"/>. Kept while it fades out.</summary>
    public string Motto { get; private set => SetProperty(ref field, value); } = "";
    public double MottoOpacity { get; private set => SetProperty(ref field, value); }

    public string Name { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>Name or text key of the active profile.</summary>
    public string Profile { get; private set => SetProperty(ref field, value); } = "";

    public bool HasProfiles { get; private set => SetProperty(ref field, value); }
    public string Games { get; private set => SetProperty(ref field, value); } = "";
    public string Sound { get; private set => SetProperty(ref field, value); } = "";
    public string Light { get; private set => SetProperty(ref field, value); } = "";
    public string Skin { get; private set => SetProperty(ref field, value); } = "";
    public LinkQuality Link { get; private set => SetProperty(ref field, value); }
    public bool AlsoBluetooth { get; private set => SetProperty(ref field, value); }
    public bool HasBattery { get; private set => SetProperty(ref field, value); }
    public string Battery { get; private set => SetProperty(ref field, value); } = "";
    public BatteryLook BatteryLook { get; private set => SetProperty(ref field, value); }
    public int BatteryPercent { get; private set => SetProperty(ref field, value); }

    public void MarkMenuUsed() => knowsMenu.Value = true;

    /// <param name="text">Empty if the animation has ended.</param>
    public void ShowMotto(string text)
    {
        MottoOpacity = text == "" ? 0 : 1;
        if (text != "")
        {
            Motto = text;
        }
    }

    public void Update(InputState s, Facts f)
    {
        Name = f.Name;
        Profile = GameProfiles.Find(profile, profile.ActiveGame)?.Name ?? "games.Usual";
        HasProfiles = profile.Games.Count > 0;
        Games = f.EmulationName;
        Skin = f.Skin;
        AlsoBluetooth = f.AlsoBluetooth;
        Link = f.Link;
        Sound = !f.IsBluetooth ? "home.SoundThroughTheCable"
            : f.SoundPlays ? "home.SoundPlays"
            : "home.SoundIsSilent";
        Light = f.Light != LightSource.Usual
            ? LightingViewModel.GetName(f.Light)
            : LightingViewModel.Modes.First(m => m.Value == profile.Lighting.Mode).Text;

        var now = _clock();
        var (lx, ly) = StickProcessor.Calibrate(s.LeftX, s.LeftY, profile.LeftStick);
        var (rx, ry) = StickProcessor.Calibrate(s.RightX, s.RightY, profile.RightStick);
        _left.Step(lx, ly, now);
        _right.Step(rx, ry, now);
        Drift.Show(_left.IsOff || _right.IsOff);
        TwoControllers.Show(f.Emulation != EmulationTarget.None && !profile.Emulation.HideRealController);
        LowBattery.Show(s.IsFullReport
            && s.Charging == ChargingState.Discharging
            && s.BatteryPercent <= profile.Lighting.LowBatteryThreshold);

        HasBattery = s.IsFullReport;
        if (!s.IsFullReport) return;

        Battery = ViewModels.Battery.Text(s);
        BatteryLook = ViewModels.Battery.GetLook(s);
        BatteryPercent = s.BatteryPercent;
    }
}
