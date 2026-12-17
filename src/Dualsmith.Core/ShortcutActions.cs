// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Effects;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core;

/// <summary>Executes shortcut actions.</summary>
internal sealed class ShortcutActions(DeviceContext pad)
{
    public void Run(Shortcut s)
    {
        var keys = AppPlatform.Current.Keys;
        switch (s.Action)
        {
            case PadAction.VolumeUp: keys.Tap(new(0xAF)); break;
            case PadAction.VolumeDown: keys.Tap(new(0xAE)); break;
            case PadAction.Mute: keys.Tap(new(0xAD)); break;
            case PadAction.PlayPause: keys.Tap(new(0xB3)); break;
            case PadAction.NextTrack: keys.Tap(new(0xB0)); break;
            case PadAction.PreviousTrack: keys.Tap(new(0xB1)); break;
            case PadAction.Screenshot or PadAction.GameBar or PadAction.TaskView or PadAction.ScreenKeyboard:
                if (AppPlatform.Current.KeysFor(s.Action) is { } known)
                {
                    keys.Tap(known);
                }

                break;
            case PadAction.Key: keys.Tap(s.Key); break;
            case PadAction.ShowBattery: ShowBattery(); break;
            case PadAction.NextProfile: AppServices.Games.ChooseNext(pad); break;
            case PadAction.LightOnOff:
                ChangeLight(l => l.Mode = l.Mode == LightMode.Off ? l.LastMode : LightMode.Off);
                break;
            case PadAction.Brighter: ChangeLight(l => l.Brightness = Math.Min(1, l.Brightness + 0.1)); break;
            case PadAction.Darker: ChangeLight(l => l.Brightness = Math.Max(0, l.Brightness - 0.1)); break;
            case PadAction.TouchpadMouse:
                pad.Profile.Trackpad.Enabled = !pad.Profile.Trackpad.Enabled;
                pad.SettingsChanged();
                pad.Show(
                    pad.Profile.Trackpad.Enabled ? ((byte)0, (byte)200, (byte)80) : ((byte)200, (byte)40, (byte)0),
                    LightEffects.LevelLeds(pad.Profile.Trackpad.Enabled ? 100 : 0),
                    0.7);
                break;
            case PadAction.Emulation:
                var target = pad.Profile.Emulation.Target is var last && last == EmulationTarget.None
                    ? EmulationTarget.Xbox360
                    : last;
                pad.Control.SwitchEmulation(pad.Emulation == null ? target : EmulationTarget.None);
                break;
            case PadAction.TurnOff: pad.Device.DisconnectBluetooth(); break;
        }
    }

    private void ChangeLight(Action<LightingSettings> change)
    {
        change(pad.Profile.Lighting);
        pad.SettingsChanged();
    }

    private void ShowBattery()
    {
        var level = pad.Device.State.BatteryPercent;
        pad.Show(LightEffects.BatteryColor(level), LightEffects.LevelLeds(level, pad.Device.HasPairedPlayerLeds), 2.5);
    }
}
