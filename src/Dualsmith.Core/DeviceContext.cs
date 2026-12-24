// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.Audio;
using Dualsmith.Core.Background;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.History;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core;

/// <summary>Everything that belongs to one connected controller.</summary>
public sealed class DeviceContext : IDisposable
{
    public DualSenseDevice Device { get; }

    /// <summary>All changes from the pages and the phone go through this.</summary>
    public IPadControl Control { get; }

    public DeviceProfile Profile { get; }

    /// <summary>Profile being edited while another one is active. Null if the pages show the active one.</summary>
    public ProfileDraft? Draft { get; set; }

    /// <summary>Profile shown on the pages, see <see cref="Draft"/>.</summary>
    public DeviceProfile Shown => Draft?.Profile ?? Profile;

    public void SaveShown()
    {
        if (Draft is { } draft)
        {
            draft.Save();
        }
        else
        {
            AppServices.Settings.Save();
        }
    }

    public LightingLayer Lighting { get; }
    public AudioLayer Audio { get; }
    public TesterLayer Tester { get; } = new();

    /// <summary>Null when connected by cable, because Windows plays the audio itself then.</summary>
    public BluetoothSound? Sound { get; }

    // Null over Bluetooth, where Sound handles the haptics.
    private readonly CableHaptics? _cableHaptics;

    private readonly IdentifyLayer _identify = new();
    private readonly FlashLayer _flash = new();
    private readonly TrackpadMouse _trackpad = new(AppPlatform.Current.Mouse);
    private readonly DesktopInput _desktop = new(AppPlatform.Current.Keys, AppPlatform.Current.Mouse);
    private readonly PadShortcuts _shortcuts;
    private readonly IdleWatch _idle = new();

    /// <summary>Tracks the gyroscope bias.</summary>
    public GyroCalibrator Gyro { get; }

    private readonly BatteryLog _battery;
    private readonly StickRestLog _rest;
    private long _batterySeen;
    private bool _trackpadOn, _disposed;

    /// <summary>Battery and stick statistics of the last weeks.</summary>
    public PadHistory History { get; }

    /// <summary>The controller has been idle long enough to be switched off.</summary>
    public bool IsIdle { get; private set; }

    // True if the background process owns the controller and this object only mirrors its state, see ApplyState.
    private readonly bool _isMirror;

    private PadState? _there;

    private readonly EmulationSwitch _emulation;
    private readonly PadCloak _cloak;
    public EmulationSession? Emulation => _emulation.Session;
    public string EmulationError => _isMirror ? _there?.Error ?? "" : _emulation.Error;

    public LightSource LightSource => Emulation?.SetsLight == true ? LightSource.Game : Lighting.Source;

    /// <summary>Current emulation.</summary>
    public EmulationTarget Running =>
        (_isMirror ? _there?.Running : Emulation?.Target) ?? EmulationTarget.None;

    public DelayStats? Delay => _isMirror ? _there?.Delay : Emulation?.Delay;

    /// <summary>What games currently see.</summary>
    public EmulationTarget Seen => IsShow ? Profile.Runs : Running;

    /// <summary>Dropouts of the Bluetooth audio, null when connected by cable.</summary>
    public (int Windows, int Sending, int Microphone)? Gaps =>
        _isMirror ? _there?.Gaps is [var windows, var sending, var microphone] ? (windows, sending, microphone) : null
        : Sound?.Gaps;

    /// <summary>Demo controller of a guide. It never reaches Windows, games or the settings.</summary>
    public bool IsShow { get; }

    public CalibrationBackups Backups { get; }

    public DeviceContext(DualSenseDevice device, DeviceProfile profile, bool isShow = false)
    {
        IsShow = isShow;
        var link = device.IsLinked && !isShow ? WindowSide.Current?.Link : null;
        _isMirror = link != null;
        Control = link != null ? new LinkedControl(this, link) : new OwnControl(this);
        Device = device;
        Profile = profile;
        Lighting = new LightingLayer(device, () => profile)
        {
            Music = MusicMeter.GetLevels,
            IsMirror = _isMirror
        };
        Audio = new AudioLayer(() => profile.Audio);
        History = isShow ? new() : AppServices.History.Get(device.Key);
        Backups = isShow ? new(null) : AppServices.Backups;
        _battery = new BatteryLog(History, AppServices.History.Save);
        _rest = new StickRestLog(History, AppServices.History.Save);
        Gyro = new GyroCalibrator(profile.Gyro, AppServices.Settings.Save)
        {
            Elsewhere = link == null ? null : start => link.SendOrder(
                new(start ? OrderKind.MeasureGyro : OrderKind.CancelGyro, device.Key))
        };
        Sound = device.IsBluetooth && !isShow && !_isMirror ? new BluetoothSound(device, Audio) : null;
        if (!device.IsBluetooth && !isShow && !_isMirror && device.ContainerId is { } container)
        {
            _cableHaptics = new CableHaptics(device, container);
        }

        _cloak = new PadCloak(profile, () => AppServices.Devices.Connections(device), AppPlatform.Current.Hiding);
        _emulation = new EmulationSwitch(device, profile, Sound, _cloak, AppPlatform.Current);

        var actions = new ShortcutActions(this);
        // Does not block the input.
        _shortcuts = new PadShortcuts(s => Task.Run(() => actions.Run(s)), () => Task.Run(AppServices.RequestApp));
        if (_isMirror) return;

        device.AddLayer(Lighting);
        device.AddLayer(Audio);
        device.AddLayer(Tester);
        device.AddLayer(_identify);
        device.AddLayer(_flash);
        device.InputReceived += OnInput;
        if (isShow) return;

        ApplySound();
        Task.Run(ReadBodyColor);
    }

    /// <summary>Applies the state sent by the background process.</summary>
    internal void ApplyState(PadState now)
    {
        var before = _there;
        _there = now;
        Lighting.SetState(now, isNewPreview: before?.Preview != now.Preview);
        Audio.Streaming = now.Streaming;
        IsIdle = now.IsIdle;
        Gyro.SetState(now.Gyro, now.GyroProgress, now.GyroRest);
    }

    /// <summary>State to send to the window process.</summary>
    internal PadState State => new(
        Device.Key,
        Running,
        EmulationError,
        Delay,
        LightSource,
        Lighting.Preview,
        Lighting.MicMuted,
        Lighting.IsNormal,
        Lighting.HasChargingPlayerLeds,
        Audio.Streaming,
        IsIdle,
        Gyro.State,
        Math.Round(Gyro.Progress, 2),
        Gyro.Rest is { } r ? [r.X, r.Y, r.Z] : null,
        Gaps is { } gaps ? [gaps.Windows, gaps.Sending, gaps.Microphone] : null);

    private void ApplySound()
    {
        var e = Profile.Emulation;
        HapticsFeel? feel = e.HapticsFromSound ? new HapticsFeel(e.HapticsStrength, e.HapticsSensitivity) : null;
        if (_cableHaptics != null)
        {
            _cableHaptics.Feel = feel;
        }

        if (Sound == null) return;

        var a = Profile.Audio;
        Sound.Source = a.SoundSource;
        Sound.PcSound = a.PcSoundOverBluetooth;
        Sound.Feel = feel;
    }

    private void Identify()
    {
        _identify.Start();
        Device.RequestOutput();
    }

    private void OnInput(DualSenseDevice device, InputState real)
    {
        Gyro.Feed(real, device.Imu);
        if (IsShow) return;

        SwitchOffIdle(real);
        RecordHistory(real);
        var s = _shortcuts.Feed(real, Profile.Shortcuts, AppServices.Settings.Settings.PsOpensApp);

        if (AppServices.AppHasPad && this == AppServices.Selected)
        {
            s = WithoutInput(s);
        }

        var emulation = Emulation;
        emulation?.Feed(device, s);

        // While emulating, the mapper also moves the pointer, because it decides what the game receives.
        var e = Profile.Emulation;
        var padIsMouse = emulation == null
            ? Profile.Trackpad.Enabled
            : e.Touchpad == TouchpadMode.Mouse || (Profile.Trackpad.Enabled && !e.TouchpadIsTaken);

        lock (_trackpad)
        {
            if (!_disposed && (emulation != null || e.KeysWithoutEmulation))
            {
                _desktop.Feed(s, Profile, device.Imu, padIsMouse);
            }
            else
            {
                _desktop.Release();
            }

            var on = Profile.Trackpad.Enabled && emulation == null && !_disposed;
            if (on)
            {
                _trackpad.Feed(s, Profile.Trackpad);
            }
            else if (_trackpadOn)
            {
                _trackpad.Release();
            }

            _trackpadOn = on;
        }
    }

    // While the app window uses the controller, games receive neutral input. The touchpad still moves the mouse
    // pointer.
    private static InputState WithoutInput(InputState s)
    {
        var copy = s.Copy();
        copy.LeftX = 128;
        copy.LeftY = 128;
        copy.RightX = 128;
        copy.RightY = 128;
        copy.L2 = 0;
        copy.R2 = 0;
        copy.DPad = DPad.None;
        copy.Buttons &= Buttons.Touchpad;

        return copy;
    }

    /// <summary>What currently drains the battery.</summary>
    public BatteryUse BatteryUse => Audio.Streaming ? BatteryUse.Sound
        : Profile.Lighting.Mode != LightMode.Off && Profile.Lighting.Brightness > 0 ? BatteryUse.Light
        : BatteryUse.Plain;

    private void RecordHistory(InputState s)
    {
        var clock = DateTime.Now;
        _rest.Feed(s, Device.Imu, DateOnly.FromDateTime(clock));
        if (Stopwatch.GetElapsedTime(_batterySeen, s.ReceivedTicks).TotalSeconds < 1) return;

        _batterySeen = s.ReceivedTicks;
        _battery.Feed(s.ReceivedTicks / (double)Stopwatch.Frequency, clock, s, BatteryUse);
    }

    private void SwitchOffIdle(InputState s)
    {
        _idle.Feed(s, Device.Imu);
        var minutes = AppServices.Settings.Settings.IdleMinutes;
        if (IsIdle || minutes <= 0 || !Device.IsBluetooth) return;

        // Used without being touched, or powered by cable.
        if (Audio.Streaming
            || Device.IsMicrophoneOn
            || !Device.OutputEnabled
            || (s.IsFullReport && s.Charging != ChargingState.Discharging))
        {
            _idle.Restart();
        }

        if (_idle.IdleSeconds < minutes * 60) return;

        IsIdle = true;
        Task.Run(async () =>
        {
            // Gives the notification time to learn the reason.
            await Task.Delay(1200);
            if (Device.DisconnectBluetooth()) return;

            _idle.Restart();
            IsIdle = false;
        });
    }

    /// <summary>
    /// The settings were changed by the controller or a game, so open pages have to refresh. The flag is true if
    /// everything changed.
    /// </summary>
    public event Action<DeviceContext, bool>? Edited;

    internal void SettingsChanged(bool all = false)
    {
        AppServices.Settings.Save();
        ApplySound();
        Device.RequestOutput();
        Edited?.Invoke(this, all);
    }

    /// <summary>Flashes the lightbar.</summary>
    internal void Show((byte, byte, byte) color, byte leds, double seconds)
    {
        _flash.Show(color, leds, seconds);
        Device.RequestOutput();
    }

    /// <summary>Switches the profile and the emulation. Must be called by <see cref="GameWatcher"/>.</summary>
    /// <param name="id">Empty for the default settings.</param>
    internal void SetGame(string id)
    {
        if (id == Profile.ActiveGame || _disposed) return;

        var next = GameProfiles.GetSettings(Profile, id);
        var was = Emulation?.Target ?? EmulationTarget.None;
        var wanted = next?.Runs ?? EmulationTarget.None;

        if (was != wanted)
        {
            StopEmulation();
        }

        if (!GameProfiles.Activate(Profile, id)) return;

        if (wanted != EmulationTarget.None && was != wanted)
        {
            Profile.Emulation.Target = wanted;
            StartEmulation();
        }
        else
        {
            ApplyHiding();
        }

        Journal.Note(Profile.ActiveGame == "" ? "The usual settings are on" : "A profile is on");
        SettingsChanged(true);
        var number = Profile.Games.FindIndex(g => g.Id == Profile.ActiveGame) + 1;
        var light = LightEffects.Color(Profile.Lighting, new InputState(), 0, double.MaxValue, default);
        Show(
            light == default ? ((byte)120, (byte)120, (byte)120) : light,
            number is 0 ? (byte)0 : OutputReportBuilder.PlayerPattern(Math.Min(number, 5)),
            1.5);
    }

    // The colour is cached, because the controller does not always respond over Bluetooth.
    private void ReadBodyColor()
    {
        try
        {
            if (Device.ReadBodyColor() is not { } code || code == Profile.BodyColor) return;

            Profile.BodyColor = code;
            AppServices.Settings.Save();
        }
        catch (Exception)
        {
            // Disconnected in the meantime. Only affects the picture.
        }
    }

    // Applies the hiding setting to the real controller.
    private void ApplyHiding()
    {
        _cloak.Refresh(out _);
        Device.FollowHiding();
    }

    /// <summary>Same after a connection was added or removed, so that a new one is hidden too.</summary>
    internal void FollowConnections()
    {
        if (!_isMirror)
        {
            _cloak.FollowConnections();
        }
    }

    /// <summary>Unhides the real controller, no matter who has hidden it.</summary>
    internal void RevealPad() => _cloak.Reveal();

    private Task SwitchEmulation(EmulationTarget target)
    {
        if (target != EmulationTarget.None)
        {
            Profile.Emulation.Target = target;
        }

        Profile.Runs = target;
        if (IsShow) return Task.CompletedTask;

        AppServices.Settings.Save();
        return Task.Run(_emulation.Follow);
    }

    public bool StartEmulation() => IsShow || _emulation.Start();

    internal void StopEmulation() => _emulation.Stop();

    // Used when this process owns the controller.
    private sealed class OwnControl(DeviceContext ctx) : IPadControl
    {
        public void SettingsChanged()
        {
            AppServices.Settings.Save();
            ctx.ApplySound();
            ctx.Device.RequestOutput();
        }

        public void HidingChanged() => ctx.ApplyHiding();
        public Task SwitchEmulation(EmulationTarget target) => ctx.SwitchEmulation(target);
        public void StopEmulation() => ctx.StopEmulation();
        public Task SwitchGame(string id) => Task.Run(() => AppServices.Games.Choose(ctx, id));
        public void Show(LightPreview light) => ctx.Lighting.Preview = light;
        public void Identify() => ctx.Identify();
        public void ResetLight() => ctx.Device.ResetLightbar();
        public void TesterChanged() => ctx.Device.RequestOutput();

        public Task<IDisposable?> PlayMelody(AudioPath path) => ctx.Sound is { } sound
            ? Task.FromResult<IDisposable?>(sound.Play(new SampleSource(Melody.Samples()), path))
            : AppPlatform.Current.Sound.PlayMelody(ctx.Audio, path, ctx.Device.ContainerId);

        public void Vibrate(bool on) => ctx.Sound?.Vibrate(on ? new VibrationTest() : null);
    }

    public void Dispose()
    {
        if (_isMirror)
        {
            Lighting.Dispose();
            return;
        }

        Device.InputReceived -= OnInput;
        lock (_trackpad)
        {
            _disposed = true;
            // Releases all pressed keys.
            _trackpad.Release();
            _desktop.Release();
        }

        AppServices.History.Save();
        _emulation.Dispose();
        Sound?.Dispose();
        _cableHaptics?.Dispose();
        Lighting.Dispose();
        Device.RemoveLayer(Lighting);
        Device.RemoveLayer(Audio);
        Device.RemoveLayer(Tester);
        Device.RemoveLayer(_identify);
        Device.RemoveLayer(_flash);
    }
}
