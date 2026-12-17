// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Settings;

namespace Dualsmith.ViewModels;

public readonly record struct Rgb(byte R, byte G, byte B)
{
    /// <summary>0xRRGGBB</summary>
    public int Number => R << 16 | G << 8 | B;

    public static Rgb From(int number) => new((byte)(number >> 16), (byte)(number >> 8), (byte)number);
}

public sealed class LightingViewModel : SettingsGroup
{
    /// <summary>All modes with their names, also used by the tray popup.</summary>
    public static readonly (LightMode Value, string Text)[] Modes =
    [
        (LightMode.Static, "lighting.SolidColor"), (LightMode.Breathing, "lighting.Breathing"),
        (LightMode.Rainbow, "lighting.Rainbow"),
        (LightMode.TwoColors, "lighting.TwoColors"), (LightMode.Heartbeat, "lighting.Pulse"),
        (LightMode.Fire, "lighting.Fire"),
        (LightMode.Aurora, "lighting.NorthernLights"), (LightMode.Ocean, "lighting.Ocean"),
        (LightMode.Storm, "lighting.Thunderstorm"),
        (LightMode.Police, "lighting.PoliceLights"),
        (LightMode.Buttons, "lighting.FlashOnButtonPress"), (LightMode.Triggers, "lighting.L2AndR2Pressure"),
        (LightMode.Stick, "lighting.ColorFromTheLeftStick"), (LightMode.Tilt, "lighting.ColorFromTilt"),
        (LightMode.MusicBeat, "lighting.MusicBeat"), (LightMode.MusicTone, "lighting.MusicTone"),
        (LightMode.MusicLevel, "lighting.MusicEqualizer"),
        (LightMode.Screen, "lighting.ScreenColors"),
        (LightMode.BatteryLevel, "lighting.ByBatteryLevel"), (LightMode.Off, "lighting.Off"),
    ];

    /// <summary>Same modes in display order for the page, where "off" is a separate switch.</summary>
    public static readonly (LightMode Value, string Text)[] UsualEffects =
    [
        (LightMode.Static, "lighting.SolidColor"), (LightMode.Breathing, "lighting.Breathing"),
        (LightMode.Heartbeat, "lighting.Pulse"), (LightMode.TwoColors, "lighting.TwoColors"),
        (LightMode.Rainbow, "lighting.Rainbow"),
        (LightMode.Fire, "lighting.Fire"), (LightMode.Ocean, "lighting.Ocean"),
        (LightMode.Aurora, "lighting.NorthernLights"),
        (LightMode.Storm, "lighting.Thunderstorm"), (LightMode.Police, "lighting.PoliceLights"),
        (LightMode.Buttons, "lighting.FlashOnButtonPress"), (LightMode.Triggers, "lighting.L2AndR2Pressure"),
        (LightMode.Stick, "lighting.ColorFromTheLeftStick"), (LightMode.Tilt, "lighting.ColorFromTilt"),
        (LightMode.BatteryLevel, "lighting.ByBatteryLevel"),
        (LightMode.MusicBeat, "lighting.Beat"), (LightMode.MusicTone, "lighting.ColorFromTheTone"),
        (LightMode.MusicLevel, "lighting.Equalizer"), (LightMode.Screen, "lighting.ScreenColors"),
    ];

    public static readonly (ChargingEffect Value, string Text)[] ChargingEffects =
    [
        (ChargingEffect.Breathing, "lighting.Breathing"), (ChargingEffect.Pulse, "lighting.Pulse"),
        (ChargingEffect.FillUp, "lighting.FillUp"),
        (ChargingEffect.Drops, "lighting.Drops"), (ChargingEffect.Lightning, "lighting.Lightning"),
        (ChargingEffect.Wave, "lighting.Wave"),
        (ChargingEffect.Rainbow, "lighting.Rainbow"),
        (ChargingEffect.BatteryColor, "lighting.ColorByCharge"), (ChargingEffect.None, "lighting.SameAsNormalLighting"),
    ];

    public static readonly (FullChargeBehavior, string)[] FullChargeChoices =
    [
        (FullChargeBehavior.SolidGreen, "lighting.Green"), (FullChargeBehavior.CustomColor, "lighting.CustomColor"),
        (FullChargeBehavior.NormalLighting, "lighting.NormalLighting"), (FullChargeBehavior.Off, "lighting.TurnOff"),
    ];

    /// <summary>The number is the player, 0 if not applicable.</summary>
    public static readonly ((PlayerLedMode Mode, int Player) Value, string Text)[] PlayerLedChoices =
    [
        ((PlayerLedMode.Player, 1), "lighting.Player1"), ((PlayerLedMode.Player, 2), "lighting.Player2"),
        ((PlayerLedMode.Player, 3), "lighting.Player3"),
        ((PlayerLedMode.Player, 4), "lighting.Player4"), ((PlayerLedMode.Player, 5), "lighting.Player5"),
        ((PlayerLedMode.Light, 0), "lighting.SameAsNormalLighting"),
        ((PlayerLedMode.Running, 0), "lighting.RunningLight"),
        ((PlayerLedMode.FromCenter, 0), "lighting.FromTheCenterOutwards"),
        ((PlayerLedMode.FillUp, 0), "lighting.FillUp"), ((PlayerLedMode.Sparkle, 0), "lighting.Sparkle"),
        ((PlayerLedMode.Triggers, 0), "lighting.L2AndR2Pressure"),
        ((PlayerLedMode.Music, 0), "lighting.MusicLoudness"), ((PlayerLedMode.Equalizer, 0), "lighting.MusicEqualizer"),
        ((PlayerLedMode.BatteryLevel, 0), "lighting.BatteryLevel"), ((PlayerLedMode.Custom, 0), "lighting.CustomSet"),
        ((PlayerLedMode.Off, 0), "lighting.PlayerLightsOff"),
    ];

    /// <summary>The player number and the custom pattern are only configured for normal lighting.</summary>
    public static readonly (PlayerLedMode Value, string Text)[] ChargingLedChoices =
    [
        (PlayerLedMode.Usual, "lighting.SameAsWithoutCharging"),
        (PlayerLedMode.Light, "lighting.SameAsTheChargingEffect"),
        (PlayerLedMode.BatteryLevel, "lighting.BatteryLevel"), (PlayerLedMode.Running, "lighting.RunningLight"),
        (PlayerLedMode.FromCenter, "lighting.FromTheCenterOutwards"), (PlayerLedMode.FillUp, "lighting.FillUp"),
        (PlayerLedMode.Sparkle, "lighting.Sparkle"), (PlayerLedMode.Triggers, "lighting.L2AndR2Pressure"),
        (PlayerLedMode.Music, "lighting.MusicLoudness"), (PlayerLedMode.Equalizer, "lighting.MusicEqualizer"),
        (PlayerLedMode.Off, "lighting.PlayerLightsOff"),
    ];

    public static readonly (LedBrightness, string)[] LedBrightnesses =
    [
        (LedBrightness.High, "lighting.High"), (LedBrightness.Medium, "lighting.Medium"),
        (LedBrightness.Low, "lighting.Low")
    ];

    /// <summary>True = the colour shows the charge level.</summary>
    public static readonly (bool, string)[] ChargingColors =
        [(true, "lighting.ColorByCharge"), (false, "lighting.CustomColor")];

    private readonly LightingSettings _l;
    private readonly Setting<bool> _gameLight;

    public Setting<LightMode> Mode { get; }
    public Setting<bool> IsOn { get; }
    /// <summary>Selected mode, also while the light is off.</summary>
    public LightMode Chosen => _l.Mode == LightMode.Off ? _l.LastMode : _l.Mode;
    public Setting<Rgb> Color { get; }
    public Setting<Rgb> Color2 { get; }
    public Setting<double> Brightness { get; }
    public Setting<double> Speed { get; }
    public Setting<bool> LowBatteryWarning { get; }
    public Setting<double> LowBatteryThreshold { get; }

    // Only the settings used by the selected effect.
    public bool UsesColor => LightEffects.UsesColor(_l.Mode);
    public bool UsesColor2 => LightEffects.UsesSecondColor(_l.Mode);
    public bool UsesBrightness => _l.Mode != LightMode.Off;
    public bool UsesSpeed => LightEffects.UsesSpeed(_l.Mode);
    public bool UsesScreen => LightEffects.UsesScreen(_l.Mode);

    public Setting<(PlayerLedMode, int)> PlayerLeds { get; }
    /// <summary>One switch per LED, or per pair on newer boards.</summary>
    public (string Name, Setting<bool> IsOn)[] CustomLeds { get; }
    public bool HasPairedLeds { get; }
    public Setting<double> PlayerLedSpeed { get; }
    public Setting<LedBrightness> PlayerLedBrightness { get; }
    public bool UsesCustomLeds => _l.PlayerLedMode == PlayerLedMode.Custom;
    public bool UsesLedSpeed => LightEffects.IsAnimated(_l.PlayerLedMode);

    public Setting<bool> ChargingEnabled { get; }
    public Setting<ChargingEffect> Charging { get; }
    public Setting<bool> ChargingBatteryColor { get; }
    public Setting<Rgb> ChargingColor { get; }
    public Setting<double> ChargingBrightness { get; }
    public Setting<double> ChargingSpeed { get; }
    public Setting<FullChargeBehavior> WhenFull { get; }
    public bool UsesFullColor => WhenFull.Value == FullChargeBehavior.CustomColor;
    public Setting<Rgb> FullColor { get; }
    /// <summary>A colour can be chosen for charging or for a full battery.</summary>
    public bool UsesChargingColors => !ChargingBatteryColor.Value || UsesFullColor;

    /// <summary>Player LEDs while charging.</summary>
    public Setting<PlayerLedMode> ChargingLeds { get; }
    public Setting<double> ChargingLedSpeed { get; }
    public bool UsesChargingLedSpeed => LightEffects.IsAnimated(ChargingLeds.Value);

    /// <summary>Whether the charging settings differ enough to be worth a preview.</summary>
    public bool CanPreviewCharging =>
        ChargingEnabled.Value || ChargingLeds.Value is not (PlayerLedMode.Usual or PlayerLedMode.Light);

    /// <summary>Previews the charging effect without a cable. Not saved.</summary>
    public Setting<bool> PreviewCharging { get; }
    /// <summary>Previews the low battery warning.</summary>
    public Setting<bool> PreviewLowBattery { get; }

    // Status texts of the sections.
    public string UsualState => GetText(Modes, _l.Mode);
    public string ChargeState => ChargingEnabled.Value ? GetText(ChargingEffects, Charging.Value) : "emulation.Off";

    public string LowBatteryState =>
        LowBatteryWarning.Value ? Loc.F("lighting.LowBatteryState", _l.LowBatteryThreshold) : "emulation.Off";

    public string PlayerLedsState => GetText(PlayerLedChoices, PlayerLeds.Value);
    public string ChargingLedsState => GetText(ChargingLedChoices, ChargingLeds.Value);

    public string NowColor { get; private set => SetProperty(ref field, value); } = "-";
    public string NowLeds { get; private set => SetProperty(ref field, value); } = "-";
    /// <summary>Why the player LEDs do not show the selected mode, or empty.</summary>
    public string LedsNote { get; private set => SetProperty(ref field, value); } = "";

    /// <summary>What currently controls the lightbar, set by the page.</summary>
    public LightSource LitBy
    {
        get;
        set
        {
            if (!SetProperty(ref field, value)) return;

            OnPropertyChanged(nameof(NowSource));
            OnPropertyChanged(nameof(Cover));
        }
    }

    public string NowSource => GetName(LitBy);

    /// <summary>Why the controller does not show the normal lighting, or empty.</summary>
    public string Cover => LitBy switch
    {
        LightSource.Charging => "lighting.CoveredByCharging",
        LightSource.Charged => "lighting.CoveredByCharged",
        LightSource.Game => "lighting.CoveredByTheGame",
        _ => ""
    };

    /// <param name="gameLight">Whether games may change the light.</param>
    public LightingViewModel(
        LightingSettings l,
        ChargingSettings c,
        Setting<bool> previewCharging,
        Action save,
        bool pairedLeds = false,
        Setting<bool>? previewLowBattery = null,
        Setting<bool>? gameLight = null) : base(save)
    {
        _gameLight = gameLight ?? new Setting<bool>(() => false, _ => { });
        PreviewLowBattery = previewLowBattery ?? new Setting<bool>(() => false, _ => { });
        HasPairedLeds = pairedLeds;
        _l = l;
        PreviewCharging = previewCharging;
        Mode = Edit(() => l.Mode, v => l.Mode = v);
        IsOn = Edit(() => l.Mode != LightMode.Off, v => l.Mode = v ? Chosen : LightMode.Off);
        Color = Edit(l.Color);
        Color2 = Edit(l.Color2);
        Brightness = Edit(() => l.Brightness, v => l.Brightness = v);
        Speed = Edit(() => l.Speed, v => l.Speed = v);
        LowBatteryWarning = Edit(() => l.LowBatteryWarning, v => l.LowBatteryWarning = v);
        LowBatteryThreshold = Edit<double>(() => l.LowBatteryThreshold, v => l.LowBatteryThreshold = (int)v);

        PlayerLeds = Edit(() => (l.PlayerLedMode, l.PlayerLedMode == PlayerLedMode.Player ? l.PlayerNumber : 0), v =>
        {
            l.PlayerLedMode = v.Item1;
            if (v.Item2 > 0)
            {
                l.PlayerNumber = v.Item2;
            }
        });
        (string, int)[] lights = pairedLeds
            ? [("1 + 5", 0b10001), ("2 + 4", 0b01010), ("3", 0b00100)]
            : [.. Enumerable.Range(0, 5).Select(i => ($"{i + 1}", 1 << i))];
        CustomLeds = [.. lights.Select(x => (x.Item1, Edit(
            () => (l.CustomPlayerLeds & x.Item2) != 0,
            v => l.CustomPlayerLeds = (byte)(v ? l.CustomPlayerLeds | x.Item2 : l.CustomPlayerLeds & ~x.Item2))))];
        PlayerLedSpeed = Edit(() => l.PlayerLedSpeed, v => l.PlayerLedSpeed = v);
        PlayerLedBrightness = Edit(() => l.PlayerLedBrightness, v => l.PlayerLedBrightness = v);

        ChargingEnabled = Edit(() => c.Enabled, v => c.Enabled = v);
        Charging = Edit(() => c.Effect, v => c.Effect = v);
        ChargingBatteryColor = Edit(() => c.UseBatteryColor, v => c.UseBatteryColor = v);
        ChargingColor = Edit(c.Color);
        ChargingBrightness = Edit(() => c.Brightness, v => c.Brightness = v);
        ChargingSpeed = Edit(() => c.Speed, v => c.Speed = v);
        ChargingLeds = Edit(() => c.PlayerLeds, v => c.PlayerLeds = v);
        ChargingLedSpeed = Edit(() => c.PlayerLedSpeed, v => c.PlayerLedSpeed = v);
        WhenFull = Edit(() => c.WhenFull, v => c.WhenFull = v);
        FullColor = Edit(c.FullColor);
    }

    public static string GetName(LightSource source) => source switch
    {
        LightSource.Charging => "lighting.ChargingEffect",
        LightSource.Charged => "lighting.SourceFullCharge",
        LightSource.Game => "lighting.SourceGame",
        _ => "lighting.SourceNormalLighting"
    };

    /// <summary>Turns off whatever currently overrides the normal lighting.</summary>
    public void Uncover()
    {
        if (LitBy == LightSource.Game)
        {
            _gameLight.Value = false;
        }
        else
        {
            ChargingEnabled.Value = false;
        }
    }

    private static string GetText<T>((T Value, string Text)[] choices, T value) =>
        choices.First(c => Equals(c.Value, value)).Text;

    private Setting<Rgb> Edit(RgbColor c) => Edit(() => new Rgb(c.R, c.G, c.B), v =>
    {
        c.R = v.R;
        c.G = v.G;
        c.B = v.B;
    });

    /// <param name="report">Last output report with the actual state of the lights.</param>
    /// <param name="chargingLeds">Use the charging mode of the player LEDs.</param>
    public void Update(byte[] report, bool chargingLeds = false)
    {
        LedsNote = chargingLeds ? "lighting.ChargingDecidesNow" : "";
        if (report.Length < 48) return;

        NowColor = $"#{report[45]:X2}{report[46]:X2}{report[47]:X2}";
        NowLeds = string.Concat(Enumerable.Range(0, 5).Select(i => (report[44] >> i & 1) != 0 ? "●" : "◯"));
    }
}
