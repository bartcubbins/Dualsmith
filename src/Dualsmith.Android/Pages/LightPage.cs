// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Views;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Remote;
using Dualsmith.ViewModels;

namespace Dualsmith.Droid;

/// <summary>
/// Lighting with one tab per situation, like on the PC. The model above shows the current state of the controller.
/// </summary>
internal sealed class LightPage(RemoteClient client) : Page(client)
{
    // The last one is a separate section.
    private const int Usual = 0, Charging = 1, Player = 2, ChargingPlayer = 3;

    // Selected section, preserved while the app runs.
    private static int _kept;

    private readonly View?[] _places = new View?[3];
    // Normal and while charging.
    private readonly View?[] _ledPlaces = new View?[2];
    private readonly EffectTiles?[] _tiles = new EffectTiles?[4];
    private readonly FrameLayout _place = new(Ui.Context), _ledPlace = new(Ui.Context);
    private int _ledTime;
    private readonly TextView _cover = Ui.Note();
    private LightingViewModel _vm = null!;

    public override View Build()
    {
        _vm = new LightingViewModel(
            Profile.Lighting,
            Profile.Charging,
            Preview(LightPreview.Charging),
            Edited(nameof(Profile.Lighting), nameof(Profile.Charging)),
            Client.Pad?.HasPairedLeds == true,
            Preview(LightPreview.LowBattery),
            new(() => Profile.Emulation.UseGameLightbar, on =>
            {
                Profile.Emulation.UseGameLightbar = on;
                Edited(nameof(Profile.Emulation))();
            }));
        // Selecting an effect turns the light on.
        Ui.Bind(_vm, _vm.IsOn.Refresh);

        var all = Ui.Groups(
            Ui.Tabs(["android.LightNormal", "android.LightCharging", "android.LightPlayer"], _kept, Choose),
            _place,
            Ui.Stack(
                Ui.Button("lighting.TakeOverTheLight", () => Client.Send(new FromPhone { ResetLight = true })),
                Ui.GroupNote("lighting.PressIfTheControllerKeepsBlinking")));
        Show();
        // Do not wait for the next message of the PC.
        StateChanged();

        return all;
    }

    private Setting<bool> Preview(LightPreview what) => new(
        () => Client.State.Preview == what,
        on => Client.Send(new FromPhone { Preview = on ? what : LightPreview.None }));

    private void Choose(int part)
    {
        if (part == _kept) return;

        // The preview belongs to the previous section.
        StopPreview();
        _kept = part;
        Show();
    }

    private void ChooseLedTime(int time)
    {
        StopPreview();
        _ledTime = time;
        _ledPlace.RemoveAllViews();
        _ledPlace.AddView(_ledPlaces[time] ??= time == 0 ? UsualLeds() : ChargingLeds());
    }

    private void Show()
    {
        _place.RemoveAllViews();
        _place.AddView(_places[_kept] ??= _kept switch
        {
            Charging => ChargingPlace(),
            Player => PlayerPlace(),
            _ => UsualPlace(),
        });
    }

    private View Tiles(int part, EffectSet effects, Func<bool> isOn) =>
        (_tiles[part] = new EffectTiles(effects, _vm, isOn)).View;

    private View UsualPlace() => Ui.Stack(
        new Segments(
            Ui.Toggle("lighting.NormalLighting", _vm.IsOn),
            Ui.ShowWhen(
                _vm,
                () => _vm.Cover != "",
                new Segment(Ui.Stack(_cover, Ui.Button("lighting.ShowThisLight", _vm.Uncover))))),
        Tiles(Usual, EffectSet.Usual(_vm, Profile.Lighting), () => _vm.IsOn.Value),
        new Segments(
            Ui.ShowWhen(_vm, () => _vm.UsesColor, Ui.ColorPick("lighting.Color", _vm.Color)),
            Ui.ShowWhen(_vm, () => _vm.UsesColor2, Ui.ColorPick("lighting.SecondColor", _vm.Color2)),
            Ui.ShowWhen(
                _vm, () => _vm.UsesBrightness, Ui.Slider("common.Brightness", 0, 1, 0.01, _vm.Brightness, Ui.Percent)),
            Ui.ShowWhen(_vm, () => _vm.UsesSpeed, Ui.Slider("lighting.Speed", 0.2, 4, 0.1, _vm.Speed, Ui.Times)),
            Ui.ShowWhen(_vm, () => _vm.UsesScreen, Ui.NoteSegment("lighting.ScreenNote"))));

    private View ChargingPlace()
    {
        bool IsOn() => _vm.ChargingEnabled.Value;

        return Ui.Groups(
            Ui.Stack(
                new Segments(
                    Ui.Toggle("lighting.WhileCharging", _vm.ChargingEnabled),
                    Ui.ShowWhen(_vm, IsOn, Ui.Toggle("lighting.ShowOnTheController", _vm.PreviewCharging))),
                Tiles(Charging, EffectSet.WhileCharging(_vm, Profile.Lighting, Profile.Charging), IsOn),
                new Segments([
                    .. Ui.ShowAllWhen(
                        _vm,
                        IsOn,
                        Ui.Slider("common.Brightness", 0, 1, 0.01, _vm.ChargingBrightness, Ui.Percent),
                        Ui.Slider("lighting.Speed", 0.2, 4, 0.1, _vm.ChargingSpeed, Ui.Times),
                        Ui.Toggle("lighting.ColorByCharge", _vm.ChargingBatteryColor)),
                    Ui.ShowWhen(
                        _vm,
                        () => IsOn() && !_vm.ChargingBatteryColor.Value,
                        Ui.ColorPick("lighting.CustomColor", _vm.ChargingColor)),
                    .. Ui.ShowAllWhen(
                        _vm,
                        IsOn,
                        Ui.Combo("lighting.WhenCharged", LightingViewModel.FullChargeChoices, _vm.WhenFull)),
                    Ui.ShowWhen(
                        _vm,
                        () => IsOn() && _vm.UsesFullColor,
                        Ui.ColorPick("lighting.FullChargeColor", _vm.FullColor))
                ])),
            new Segments([
                Ui.Toggle("lighting.LowBattery", _vm.LowBatteryWarning, "lighting.LowBatteryNote"),
                .. Ui.ShowAllWhen(
                    _vm,
                    () => _vm.LowBatteryWarning.Value,
                    Ui.Slider("lighting.LowBatteryThreshold", 5, 45, 10, _vm.LowBatteryThreshold, v => $"{v:0}%"),
                    Ui.Toggle("lighting.ShowOnTheController", _vm.PreviewLowBattery))
            ]));
    }

    private View PlayerPlace()
    {
        ChooseLedTime(_ledTime);
        return Ui.Stack(
            Ui.Tabs(["lighting.WithoutCharging", "lighting.WhileCharging"], _ledTime, ChooseLedTime), _ledPlace);
    }

    private View ChargingLeds() => Ui.Stack(
        Tiles(
            ChargingPlayer,
            EffectSet.PlayerLightsWhileCharging(_vm, Profile.Lighting, Profile.Charging),
            () => true),
        new Segments(
            Ui.ShowWhen(
                _vm,
                () => _vm.CanPreviewCharging,
                Ui.Toggle("lighting.ShowOnTheController", _vm.PreviewCharging)),
            Ui.ShowWhen(
                _vm,
                () => _vm.UsesChargingLedSpeed,
                Ui.Slider("lighting.Speed", 0.2, 4, 0.1, _vm.ChargingLedSpeed, Ui.Times)),
            Ui.Combo("common.Brightness", LightingViewModel.LedBrightnesses, _vm.PlayerLedBrightness)));

    private View UsualLeds() => Ui.Stack(
        Tiles(Player, EffectSet.PlayerLights(_vm, Profile.Lighting), () => true),
        new Segments([
            .. Ui.ShowAllWhen(
                _vm,
                () => _vm.UsesCustomLeds,
                [.. _vm.CustomLeds.Select(led => Ui.Toggle(led.Name, led.IsOn))]),
            Ui.ShowWhen(
                _vm, () => _vm.UsesLedSpeed, Ui.Slider("lighting.Speed", 0.2, 4, 0.1, _vm.PlayerLedSpeed, Ui.Times)),
            Ui.Combo("common.Brightness", LightingViewModel.LedBrightnesses, _vm.PlayerLedBrightness),
            Ui.ShowWhen(_vm, () => _vm.HasPairedLeds, Ui.NoteSegment("lighting.TheLightsWorkInPairs"))
        ]));

    public override void Refresh() => _vm.Refresh();

    public override void StateChanged()
    {
        _vm.LitBy = Client.State.Light;
        _cover.Show(Loc.T(_vm.Cover));
        _vm.PreviewCharging.Refresh();
        _vm.PreviewLowBattery.Refresh();
    }

    public override void Frame(InputState s) =>
        _tiles[_kept == Player && _ledTime == 1 ? ChargingPlayer : _kept]?.Update();

    private void StopPreview()
    {
        if (Client.State.Preview != LightPreview.None)
        {
            Client.Send(new FromPhone { Preview = LightPreview.None });
        }
    }

    public override void Close()
    {
        StopPreview();
        base.Close();
    }
}
