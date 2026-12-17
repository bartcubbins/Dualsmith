// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.Background;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Effects;

/// <summary>
/// Base output layer: lightbar, player LEDs, mute LED, plus charging and low battery effects.
/// </summary>
public sealed class LightingLayer : IOutputLayer, IDisposable
{
    private readonly DualSenseDevice _device;
    private readonly Func<DeviceProfile> _profile;
    private bool _prevMute;
    // Stopwatch ticks, 0 = never.
    private long _lastPress;

    public int Priority => 0;

    /// <summary>Mic mute state toggled by the Mute button.</summary>
    public bool MicMuted { get; set; }

    /// <summary>The Mute button toggled the microphone. Raised on the input thread.</summary>
    public event Action? MuteToggled;

    public LightPreview Preview { get; set; }

    /// <summary>What currently controls the lightbar. A game can still override it.</summary>
    public LightSource Source { get; private set; }

    /// <summary>The light is not overridden by charging or a low battery.</summary>
    public bool IsNormal { get; private set; }

    /// <summary>The player LEDs currently use the charging settings.</summary>
    public bool HasChargingPlayerLeds { get; private set; }

    /// <summary>Current audio levels. Only called by effects that need them.</summary>
    public Func<MusicLevels>? Music { get; init; }

    /// <summary>
    /// Current screen colour. Only called when needed. Provided by the app, because Core does not reference Direct3D.
    /// </summary>
    public static Func<(byte R, byte G, byte B)>? Screen { get; set; }

    /// <summary>The lighting is computed in another process and only mirrored here.</summary>
    internal bool IsMirror { get; init; }

    internal void SetState(PadState now, bool isNewPreview)
    {
        (Source, MicMuted) = (now.Light, now.MicMuted);
        (IsNormal, HasChargingPlayerLeds) = (now.IsNormalLight, now.HasChargingLeds);
        if (isNewPreview)
        {
            // Otherwise it may be older than the local selection.
            Preview = now.Preview;
        }
    }

    public LightingLayer(DualSenseDevice device, Func<DeviceProfile> profile)
    {
        _device = device;
        _profile = profile;
        _device.InputReceived += OnInput;
    }

    private void OnInput(DualSenseDevice d, InputState s)
    {
        var mute = s.IsPressed(Buttons.Mute);
        if (!IsMirror && mute && !_prevMute && _profile().Lighting.MuteButtonToggles)
        {
            MicMuted = !MicMuted;
            d.RequestOutput();
            MuteToggled?.Invoke();
        }

        _prevMute = mute;
        if (s.Buttons != Buttons.None)
        {
            _lastPress = s.ReceivedTicks;
        }
    }

    public void Apply(DualSenseDevice device, OutputState o, double t)
    {
        var profile = _profile();
        var lighting = profile.Lighting;
        var charging = profile.Charging;
        var s = device.State;

        var isReal = Preview == LightPreview.None && s.IsFullReport;
        var isCharging = Preview == LightPreview.Charging || (isReal && s.Charging == ChargingState.Charging);
        var isFull = isReal && s.Charging == ChargingState.Full;
        var isLow = Preview == LightPreview.LowBattery || (isReal
            && s.Charging == ChargingState.Discharging
            && s.BatteryPercent <= lighting.LowBatteryThreshold);
        var isOnCable = isCharging || isFull;
        var hasOwnLeds = isOnCable && charging.PlayerLeds is not (PlayerLedMode.Usual or PlayerLedMode.Light);

        ApplyNormal(device, o, lighting, isOnCable ? charging : null, t);
        o.MicMute = MicMuted;
        o.MuteLed = lighting.MuteButtonToggles ? (MicMuted ? MuteLed.On : MuteLed.Off) : lighting.MuteLed;

        IsNormal = !(charging.Enabled && isOnCable) && !hasOwnLeds && !(lighting.LowBatteryWarning && isLow);
        Source = charging.Enabled && isCharging && charging.Effect != ChargingEffect.None ? LightSource.Charging
            : charging.Enabled && isFull && charging.WhenFull != FullChargeBehavior.NormalLighting ? LightSource.Charged
            : LightSource.Usual;
        HasChargingPlayerLeds = hasOwnLeds
            || (Source != LightSource.Usual && charging.PlayerLeds == PlayerLedMode.Light);

        if (Source == LightSource.Charging)
        {
            ApplyCharging(device, o, charging, t);
        }
        else if (Source == LightSource.Charged)
        {
            ApplyFull(o, charging);
        }
        else if (lighting.LowBatteryWarning && isLow)
        {
            // Two short red flashes every 3 seconds.
            var phase = t % 3.0;
            if (phase is < 0.15 or > 0.3 and < 0.45)
            {
                SetLight(o, (255, 0, 0));
            }
        }
    }

    // Charging: null if the controller is not charging.
    private void ApplyNormal(
        DualSenseDevice device, OutputState o, LightingSettings l, ChargingSettings? charging, double t)
    {
        var s = device.State;
        var sincePress = _lastPress == 0 ? double.MaxValue : Stopwatch.GetElapsedTime(_lastPress).TotalSeconds;
        var music = Music != null && LightEffects.UsesMusic(l, charging) ? Music() : default;
        var screen = Screen != null && LightEffects.UsesScreen(l.Mode) ? Screen() : default;

        SetLight(o, LightEffects.Color(l, s, t, sincePress, music, screen));
        o.PlayerLedBrightness = l.PlayerLedBrightness;

        var (leds, _) = LightEffects.GetPlayerLeds(l, charging);
        o.PlayerLeds = LightEffects.PlayerLeds(
            l, s, t, device.HasPairedPlayerLeds, music, sincePress, screen, charging);
        o.PlayerLedsInstant = LightEffects.IsAnimated(leds) || LightEffects.IsFollowing(leds);
        o.HasPlayerNumber = leds == PlayerLedMode.Player;

        if (Preview == LightPreview.Charging && charging?.PlayerLeds == PlayerLedMode.BatteryLevel)
        {
            o.PlayerLeds = LightEffects.LevelLeds(PreviewPercent(t), device.HasPairedPlayerLeds);
        }
    }

    private void ApplyCharging(DualSenseDevice device, OutputState o, ChargingSettings c, double t)
    {
        var percent = Preview == LightPreview.Charging ? PreviewPercent(t) : device.State.BatteryPercent;
        SetLight(o, LightEffects.Charging(c, percent, t, out var leds, device.HasPairedPlayerLeds));

        if (c.PlayerLeds == PlayerLedMode.Light)
        {
            SetLeds(o, leds);
        }
    }

    // A simulated battery that is full after ten seconds.
    private static int PreviewPercent(double t) => (int)(t * 10 % 100);

    private void ApplyFull(OutputState o, ChargingSettings c)
    {
        switch (c.WhenFull)
        {
            case FullChargeBehavior.SolidGreen: SetLight(o, (0, 255, 60)); break;
            case FullChargeBehavior.CustomColor: SetLight(o, (c.FullColor.R, c.FullColor.G, c.FullColor.B)); break;
            case FullChargeBehavior.Off: SetLight(o, (0, 0, 0)); break;
        }

        if (c.PlayerLeds == PlayerLedMode.Light)
        {
            SetLeds(o, c.WhenFull == FullChargeBehavior.Off ? (byte)0 : (byte)0b11111);
        }
    }

    private static void SetLeds(OutputState o, byte leds) =>
        (o.PlayerLeds, o.PlayerLedsInstant, o.HasPlayerNumber) = (leds, true, false);

    private static void SetLight(OutputState o, (byte R, byte G, byte B) color) =>
        (o.LightR, o.LightG, o.LightB) = color;

    public void Dispose() => _device.InputReceived -= OnInput;
}
