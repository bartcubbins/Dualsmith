// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dualsmith.Core.Audio;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;

namespace Dualsmith.Core.Remote;

/// <summary>Exposes the controllers to the remote server.</summary>
public sealed class RemotePads : IRemoteHost
{
    private readonly object _lock = new();
    private Dictionary<DeviceContext, Pad> _pads = [];

    public string Name => Environment.MachineName;

    public IReadOnlyList<IRemotePad> Pads
    {
        get
        {
            var now = AppServices.NamedDevices()
                .Select(d => (Context: AppServices.GetContext(d.Device), d.Name))
                .Where(d => d.Context != null)
                .ToList();
            lock (_lock)
            {
                _pads = now.ToDictionary(
                    d => d.Context!, d => _pads.GetValueOrDefault(d.Context!) ?? new Pad(d.Context!));
                foreach (var (context, name) in now)
                {
                    _pads[context!].Name = name;
                }

                return now.Select(IRemotePad (d) => _pads[d.Context!]).ToArray();
            }
        }
    }

    public IRemotePad? Selected
    {
        get
        {
            var all = Pads;
            var selected = AppServices.Selected;
            return all.FirstOrDefault(p => ((Pad)p).Context == selected) ?? all.FirstOrDefault();
        }
    }

    public RemoteOverlay Overlay
    {
        get
        {
            var server = AppServices.Overlay;
            return new(
                AppServices.Settings.Settings.Overlay, server.Address, server.Viewers, server.State, server.Error);
        }
    }

    public void EditOverlay(OverlaySettings settings)
    {
        var now = AppServices.Settings.Settings.Overlay;
        var was = now.Enabled;
        // The phone may have an outdated port or none.
        settings.Port = now.Port;
        SettingsCopy.CopyTo(settings, now);
        AppServices.Settings.Save();

        if (was == now.Enabled)
        {
            AppServices.Overlay.SettingsChanged();
        }
        else if (was)
        {
            AppServices.Overlay.Stop();
        }
        else
        {
            AppServices.Overlay.Start();
        }
    }

    // Queries the driver, so do not call it too often.
    private static bool CanHide
    {
        get
        {
            var now = Environment.TickCount64;
            if (now < _askHiding) return field;

            _askHiding = now + 10_000;
            return field = AppPlatform.Current.Hiding.IsAvailable(out _);
        }
    }

    private static long _askHiding;

    private sealed class Pad(DeviceContext context) : IRemotePad
    {
        private readonly string _id = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(context.Device.Key)), 0, 8);

        public DeviceContext Context => context;
        public string Name { get; set; } = context.Device.DisplayName;
        public DeviceProfile Profile => context.Profile;

        public RemotePad About => new(
            _id,
            Name,
            context.Device.IsEdge,
            context.Device.IsBluetooth,
            context.Device.HasPairedPlayerLeds,
            context.Profile.BodyColor,
            AppServices.Settings.Settings.GetSkinId(context.Profile),
            context.Device.State is { IsFullReport: true } s
                ? new(s.BatteryPercent, s.Charging, context.Profile.Lighting.LowBatteryThreshold)
                : null);

        public RemoteState State => new(
            context.Running,
            context.EmulationError,
            CanHide,
            context.LightSource,
            context.Lighting.Preview,
            context.Lighting.MicMuted,
            context.Profile.ActiveGame,
            _sound?.Tone ?? TestTone.Off,
            context.Device.Link,
            AppPlatform.Current.Supports(EmulationTarget.XboxSeries));

        public byte[] LiveState(Quaternion rotation) =>
            Remote.LiveState.Pack(
                context.Device.LastRawReport, context.Device.IsBluetooth, context.Device.LastOutputReport, rotation);

        private sealed class Listener(DualSenseDevice device, Action<InputState, ImuCalibration?> report) : IDisposable
        {
            public Listener Start()
            {
                device.InputReceived += On;
                return this;
            }

            private void On(DualSenseDevice d, InputState s) => report(s, d.Imu);

            public void Dispose() => device.InputReceived -= On;
        }

        public IDisposable Listen(Action<InputState, ImuCalibration?> report) =>
            new Listener(context.Device, report).Start();

        public void SettingsChanged(bool hidingChanged)
        {
            context.Control.SettingsChanged();

            if (hidingChanged)
            {
                context.Control.HidingChanged();
            }
        }

        public void SwitchEmulation(EmulationTarget target) => context.Control.SwitchEmulation(target);
        public void SwitchGame(string id) => context.Control.SwitchGame(id);

        public void Show(LightPreview light) => context.Control.Show(light);

        public void Identify() => context.Control.Identify();
        public void ResetLight() => context.Control.ResetLight();

        public RemotePaint Paint
        {
            get
            {
                var s = AppServices.Settings.Settings;
                return new(s.GetSkinId(context.Profile), [.. s.OwnSkins]);
            }
        }

        public void EditPaint(RemotePaint paint)
        {
            context.Profile.Skin = paint.Skin;
            AppServices.Settings.Settings.OwnSkins = [.. paint.Own];
            AppServices.Settings.Save();
        }

        private const double ShakeSeconds = 1.5;
        private SoundTestViewModel? _sound;
        private int _tests;

        public void Test(RemoteTest test)
        {
            static byte? Motor(byte strength) => strength > 0 ? strength : null;

            var trigger = test.Resistance ? new TriggerEffect { Type = TriggerEffectType.Weapon } : null;
            var layer = context.Tester;
            layer.RumbleLeft = Motor(test.Left);
            layer.RumbleRight = Motor(test.Right);
            layer.LeftTrigger = trigger;
            layer.RightTrigger = trigger;
            context.Control.TesterChanged();

            var number = Interlocked.Increment(ref _tests);
            if (test is { Left: 0, Right: 0 }) return;

            // The connection may be lost, so do not rely on the phone to stop the motors.
            Task.Delay(TimeSpan.FromSeconds(ShakeSeconds)).ContinueWith(_ =>
            {
                if (number != Volatile.Read(ref _tests)) return;

                layer.RumbleLeft = null;
                layer.RumbleRight = null;
                context.Control.TesterChanged();
            });
        }

        public void Play(TestTone tone)
        {
            var sound = _sound ??= context.CreateSoundTest();
            sound.Play(tone);

            if (tone != TestTone.Off)
            {
                Task.Delay(TimeSpan.FromSeconds(SoundTestViewModel.ToneSeconds + 0.2)).ContinueWith(_ => sound.Tick());
            }
        }

        public void StopTest()
        {
            Interlocked.Increment(ref _tests);
            context.Tester.Reset();
            context.Control.TesterChanged();
            _sound?.StopTest();

            if (context.Gyro.State == GyroMeasuring.Running)
            {
                context.Gyro.Cancel();
            }
        }

        public void BackUpCalibration()
        {
            try
            {
                context.Backups.Add(
                    context.Device.Key,
                    new CalibrationBackup
                    {
                        CreatedAt = DateTime.Now,
                        Software = SoftwareCalibration.From(context.Profile)
                    });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                ErrorLog.Once("Backup of the calibration", ex);
            }
        }

        public RemoteGyro Gyro
        {
            get
            {
                var used = context.Profile.Gyro;
                var rest = context.Gyro.Rest;

                double? Speed(Vector3 correction) => rest is { } r ? Math.Round((r - correction).Length(), 3) : null;

                return new(
                    context.Gyro.State,
                    Math.Round(context.Gyro.Progress, 2),
                    used.Automatic,
                    used.At,
                    Speed(Vector3.Zero),
                    Speed(used.Bias));
            }
        }

        public void Calibrate(GyroAction action)
        {
            var vm = context.CreateGyro();
            switch (action)
            {
                case GyroAction.Start: vm.Start(); break;
                case GyroAction.Cancel: vm.Cancel(); break;
                case GyroAction.Reset: vm.Reset.Execute(null); break;
                case GyroAction.Automatic: vm.Automatic.Value = true; break;
                case GyroAction.ByHand: vm.Automatic.Value = false; break;
            }
        }

        public RemoteHealth Health =>
            new(context.History, context.BatteryUse, context.Device.Firmware?.UpdateVersionText ?? "");

        public LinkHistory Link => context.Device.LinkHistory;
        public RemoteUsage? Usage { get; private set; }

        public void ReadUsage() => Task.Run(() =>
        {
            var device = context.Device;
            Usage = new(device.ReadUsageBlock() ?? [], device.Firmware?.UpdateVersion ?? 0);
        });

        public void EditProfiles(ProfileEdit edit)
        {
            var games = context.CreateGames(AppServices.Settings.Save);
            var name = string.Concat((edit.Name ?? "").Where(c => !char.IsControl(c))).Trim();
            var known = games.All.FirstOrDefault(g => g.Id == edit.Id);

            switch (edit.Change)
            {
                case ProfileChange.Add:
                    games.Add(name);
                    break;
                case ProfileChange.Rename when known is { IsUsual: false } && name != "":
                    known.Name.Value = name;
                    break;
                case ProfileChange.Remove when known is { IsUsual: false }:
                    _ = games.Remove(known.Id);
                    break;
                case ProfileChange.Copy when known != null:
                    try
                    {
                        games.Duplicate(known.Id, AppServices.Icons);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // The icon could not be copied.
                        ErrorLog.Once("Copy of a profile", ex);
                    }

                    break;
            }
        }

        public void Switch(RemotePower power)
        {
            var device = context.Device;
            if (device.IsDemo) return;

            // Both wait for the controller, so do not block the connection.
            Task.Run(() => power == RemotePower.Off ? device.DisconnectBluetooth() : device.Restart());
        }
    }
}
