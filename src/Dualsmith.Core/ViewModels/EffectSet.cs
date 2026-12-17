// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Effects;
using Dualsmith.Core.Settings;

namespace Dualsmith.ViewModels;

/// <param name="Text">Text key.</param>
public sealed record EffectTile(string Text, EffectPicture Picture, Func<bool> IsChosen, Action Choose);

/// <summary>Selectable effects with previews, shared by the PC and the phone.</summary>
/// <param name="Look">
/// Combined settings that affect the previews. If the value differs, they have to be redrawn.
/// </param>
public sealed record EffectSet(IReadOnlyList<EffectTile> Tiles, Func<object> Look)
{
    /// <summary>Selecting an effect also turns the light on.</summary>
    public static EffectSet Usual(LightingViewModel vm, LightingSettings light) => new(
        [
            .. LightingViewModel.UsualEffects.Select(m => new EffectTile(
                m.Text,
                new LightStrip(light, m.Value),
                () => vm.Chosen == m.Value,
                () => vm.Mode.Value = m.Value))
        ],
        () => (vm.Color.Value, vm.Color2.Value));

    public static EffectSet WhileCharging(LightingViewModel vm, LightingSettings light, ChargingSettings charging) =>
        new(
            [
                .. LightingViewModel.ChargingEffects.Select(c => new EffectTile(
                    c.Text,
                    new ChargingStrip(charging, light, c.Value),
                    () => vm.Charging.Value == c.Value,
                    () => vm.Charging.Value = c.Value))
            ],
            () =>
            (
                vm.ChargingColor.Value,
                vm.ChargingBatteryColor.Value,
                vm.Mode.Value,
                vm.Color.Value,
                vm.Color2.Value));

    public static EffectSet PlayerLights(LightingViewModel vm, LightingSettings light) => new(
        [
            .. LightingViewModel.PlayerLedChoices.Select(c => new EffectTile(
                c.Text,
                new PlayerLightsPicture(light, c.Value.Mode, c.Value.Player, vm.HasPairedLeds),
                () => vm.PlayerLeds.Value == c.Value,
                () => vm.PlayerLeds.Value = c.Value))
        ],
        () => (light.CustomPlayerLeds, light.Mode));

    public static EffectSet PlayerLightsWhileCharging(
        LightingViewModel vm, LightingSettings light, ChargingSettings charging) => new(
        [
            .. LightingViewModel.ChargingLedChoices.Select(c => new EffectTile(
                c.Text,
                new PlayerLightsPicture(light, c.Value, 0, vm.HasPairedLeds, charging),
                () => vm.ChargingLeds.Value == c.Value,
                () => vm.ChargingLeds.Value = c.Value))
        ],
        () => (vm.PlayerLeds.Value, light.CustomPlayerLeds, light.Mode, charging.Enabled, charging.Effect));
}
