// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Audio;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Settings;

namespace Dualsmith.ViewModels;

/// <summary>Creates view models that are used in several places.</summary>
internal static class ContextViewModels
{
    public static EmulationViewModel CreateEmulation(this DeviceContext ctx, Action save) =>
        new(
            ctx.Profile.Emulation,
            ctx.Device.IsEdge,
            ctx.Control.SwitchEmulation,
            ctx.Control.HidingChanged,
            ctx.Device.RequestOutput,
            save);

    /// <summary>For the profile shown in the window. If it is not active, changes are only stored.</summary>
    public static EmulationViewModel CreateReadOnlyEmulation(this DeviceContext ctx)
    {
        if (ctx.Draft is not { } draft) return ctx.CreateEmulation(ctx.Control.SettingsChanged);

        return new(draft.Profile.Emulation, ctx.Device.IsEdge, target =>
        {
            if (target != EmulationTarget.None)
            {
                draft.Profile.Emulation.Target = target;
            }

            draft.Profile.Runs = target;
            draft.Save();
            return Task.CompletedTask;
        }, () => { }, () => { }, draft.Save);
    }

    public static GamesViewModel CreateGames(this DeviceContext ctx, Action save) =>
        new(ctx.Profile, ctx.Control.SwitchGame, save);

    public static GyroCalibrationViewModel CreateGyro(this DeviceContext ctx) =>
        new(ctx.Gyro, ctx.Profile.Gyro, AppServices.Settings.Save);

    public static SoundTestViewModel CreateSoundTest(this DeviceContext ctx)
    {
        var device = ctx.Device;
        var platform = AppPlatform.Current.Sound;
        return new SoundTestViewModel(c => device.SendTestCommand(c),
            tone =>
            {
                var path = tone == TestTone.Speaker ? AudioPath.Speaker : AudioPath.Headphones;
                return ctx.Control.PlayMelody(path);
            },
            () => device.IsBluetooth
                ? Task.FromResult<IMicrophone?>(BluetoothMicrophone.Open(device))
                : platform.Record(device.ContainerId),
            platform.Play);
    }

    public static LightingViewModel CreateLighting(this DeviceContext ctx, Action save) =>
        Lighting(ctx, ctx.Profile, ctx.Lighting, save);

    /// <summary>For the profile shown in the window.</summary>
    public static LightingViewModel CreateReadOnlyLighting(this DeviceContext ctx) =>
        Lighting(ctx, ctx.Shown, ctx.Lighting, ctx.SaveShown);

    private static LightingViewModel Lighting(DeviceContext ctx, DeviceProfile p, LightingLayer layer, Action save)
    {
        return new(
            p.Lighting,
            p.Charging,
            Preview(LightPreview.Charging),
            save,
            ctx.Device.HasPairedPlayerLeds,
            Preview(LightPreview.LowBattery),
            new(() => p.Emulation.UseGameLightbar, on =>
            {
                p.Emulation.UseGameLightbar = on;
                save();
            }));

        Setting<bool> Preview(LightPreview what) =>
            new(() => layer.Preview == what, on => ctx.Control.Show(on ? what : LightPreview.None));
    }
}
