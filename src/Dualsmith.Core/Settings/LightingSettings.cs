// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.Settings;

public enum LightMode
{
    Static, Breathing, Rainbow, BatteryLevel, Off,
    TwoColors, Heartbeat, Fire, Aurora, Ocean, Police, Storm,
    Buttons, Triggers, Tilt, Stick,   // driven by the controller
    MusicBeat, MusicTone, MusicLevel, // driven by the audio of the PC
    Screen,                           // driven by the colours of the screen
}

public enum PlayerLedMode
{
    Player, Custom, BatteryLevel, Off,
    Running, FromCenter, FillUp, Sparkle,
    Triggers, Music, Equalizer,
    Light, // same as the lightbar
    Usual, // only for charging: same as without charging
}

public enum ChargingEffect
{
    None,         // keep normal lighting
    BatteryColor, // red -> yellow -> green by level
    Breathing,    // breathing in battery colour or custom colour
    Pulse,        // short heartbeat pulses
    Rainbow,
    Wave,         // colour wave + player LEDs running
    FillUp,       // player LEDs fill up to the current level, lightbar brightens
    Drops,        // like FillUp, but the lights arrive one by one from the right
    Lightning,    // dim battery colour with white flashes
}

public enum FullChargeBehavior { SolidGreen, NormalLighting, Off, CustomColor }

public sealed class RgbColor
{
    public byte R { get; set; }
    public byte G { get; set; }
    public byte B { get; set; }

    public RgbColor() { }
    public RgbColor(byte r, byte g, byte b) { R = r; G = g; B = b; }
}

public sealed class LightingSettings
{
    public LightMode Mode
    {
        get;
        set
        {
            if (value == LightMode.Off && field != LightMode.Off)
            {
                LastMode = field;
            }

            field = value;
        }
    } = LightMode.Static;

    /// <summary>
    /// Restored when the light is turned back on. Declared after the mode so that loading does not overwrite it.
    /// </summary>
    public LightMode LastMode { get; set; } = LightMode.Static;

    public RgbColor Color { get; set; } = new(0, 80, 255);
    public RgbColor Color2 { get; set; } = new(255, 0, 120);
    public double Brightness { get; set; } = 1.0;
    public double Speed { get; set; } = 1.0;

    public PlayerLedMode PlayerLedMode { get; set; } = PlayerLedMode.Player;
    public int PlayerNumber { get; set; } = 1;
    public byte CustomPlayerLeds { get; set; } = 0b00100;
    public double PlayerLedSpeed { get; set; } = 1.0;
    public LedBrightness PlayerLedBrightness { get; set; } = LedBrightness.High;

    public MuteLed MuteLed { get; set; } = MuteLed.Off;
    /// <summary>The Mute button toggles the microphone and its LED, like on a PS5.</summary>
    public bool MuteButtonToggles { get; set; } = true;

    public bool LowBatteryWarning { get; set; } = true;
    public int LowBatteryThreshold { get; set; } = 15;
}

public sealed class ChargingSettings
{
    public bool Enabled { get; set; } = true;
    public ChargingEffect Effect { get; set; } = ChargingEffect.Breathing;
    public bool UseBatteryColor { get; set; } = true;
    public RgbColor Color { get; set; } = new(255, 140, 0);
    public double Speed { get; set; } = 1.0;
    public double Brightness { get; set; } = 1.0;
    public PlayerLedMode PlayerLeds { get; set; } = PlayerLedMode.Light;
    public double PlayerLedSpeed { get; set; } = 1.0;
    public FullChargeBehavior WhenFull { get; set; } = FullChargeBehavior.SolidGreen;
    public RgbColor FullColor { get; set; } = new(0, 255, 60);
}
