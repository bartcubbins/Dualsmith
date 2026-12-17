// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

/// <summary>Effect previews and states of the lighting page.</summary>
public class LightingPageTests
{
    private static LightingViewModel Create(LightingSettings l, ChargingSettings c) =>
        new(l, c, new Setting<bool>(() => false, _ => { }), () => { });

    private static void AssertPictures(IEnumerable<(string Text, EffectPicture Picture)> all)
    {
        var seen = new HashSet<string>();
        foreach (var (text, picture) in all)
        {
            picture.Draw(0);
            var first = picture.Pixels.ToArray();
            Assert.True(seen.Add(Convert.ToHexString(first)), $"{text} looks like another one");

            picture.Draw(0.9);
            Assert.True(picture.Moves == !first.SequenceEqual(picture.Pixels), $"{text} moves: {picture.Moves}");
        }
    }

    [Fact]
    public void ChargingEffectsHavePictures() =>
        AssertPictures(LightingViewModel.ChargingEffects.Select(c =>
            (c.Text, (EffectPicture)new ChargingStrip(new ChargingSettings(), new LightingSettings(), c.Value))));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PlayerLightModesHavePictures(bool paired)
    {
        foreach (var ((mode, player), text) in LightingViewModel.PlayerLedChoices)
        {
            var picture = new PlayerLightsPicture(new LightingSettings(), mode, player, paired);
            picture.Draw(0);
            Assert.True(picture.Pixels.Max() == 255, text);
            Assert.Equal(mode != PlayerLedMode.Off, picture.Pixels.Where((_, i) => i % 4 != 3).Max() > 200);
        }
    }

    [Fact]
    public void PlayerLightsPictureFollowsLightbar()
    {
        foreach (var mode in Enum.GetValues<LightMode>())
        {
            var picture = new PlayerLightsPicture(new LightingSettings { Mode = mode }, PlayerLedMode.Light, 0, false);
            var seen = new HashSet<string>();
            for (var i = 0; i < 60; i++)
            {
                picture.Draw(0.1);
                seen.Add(Convert.ToHexString(picture.Pixels));
            }

            Assert.True(picture.Moves == seen.Count > 1, $"{mode}: {seen.Count}");
        }
    }

    [Fact]
    public void PlayerLightsMoveWhileCharging()
    {
        foreach (var paired in new[] { false, true })
        {
            foreach (var effect in Enum.GetValues<ChargingEffect>())
            {
                var charging = new ChargingSettings { Effect = effect };
                var picture = new PlayerLightsPicture(
                    new LightingSettings(), PlayerLedMode.Light, 0, paired, charging);
                var seen = new HashSet<string>();
                for (var i = 0; i < 100; i++)
                {
                    picture.Draw(0.1);
                    seen.Add(Convert.ToHexString(picture.Pixels));
                }

                Assert.True(picture.Moves == seen.Count > 1, $"{effect}, pairs {paired}: {seen.Count}");
            }
        }
    }

    [Fact]
    public void ChargingPicturesShowNormalChoice()
    {
        var light = new LightingSettings { PlayerNumber = 3 };
        var off = new ChargingSettings { Enabled = false, PlayerLedSpeed = 2 };
        var usual = Drawn(new PlayerLightsPicture(light, PlayerLedMode.Player, 3, false));

        Assert.Equal(usual, Drawn(new PlayerLightsPicture(light, PlayerLedMode.Usual, 0, false, off)));
        Assert.Equal(usual, Drawn(new PlayerLightsPicture(light, PlayerLedMode.Light, 0, false, off)));
        light.PlayerLedMode = PlayerLedMode.Running;
        Assert.True(new PlayerLightsPicture(light, PlayerLedMode.Usual, 0, false, off).Moves);

        static byte[] Drawn(PlayerLightsPicture picture)
        {
            picture.Draw(0);
            return picture.Pixels;
        }
    }

    /// <summary>The charging setting also applies with a full battery, but only while connected by cable.</summary>
    [Theory]
    [InlineData(PlayerLedMode.Usual, 0b00100, 0b00100)]
    [InlineData(PlayerLedMode.Light, 0b01110, 0b11111)]
    [InlineData(PlayerLedMode.BatteryLevel, 0b01110, 0b01110)]
    [InlineData(PlayerLedMode.Off, 0, 0)]
    public void PlayerLightsHaveChargingMode(PlayerLedMode mode, byte charging, byte full)
    {
        var profile = new DeviceProfile();
        profile.Charging.Effect = ChargingEffect.BatteryColor;
        profile.Charging.PlayerLeds = mode;
        // This device has paired LEDs.
        using var device = new DualSenseDevice(new SilentHid());
        using var layer = new LightingLayer(device, () => profile);
        device.State.IsFullReport = true;
        device.State.BatteryPercent = 60;

        Assert.Equal((0b00100, true, false), Leds(ChargingState.Discharging));
        Assert.Equal(
            (charging, mode == PlayerLedMode.Usual, mode != PlayerLedMode.Usual), Leds(ChargingState.Charging));
        Assert.Equal(full, Leds(ChargingState.Full).Leds);

        // Without a charging effect there is nothing to follow, but a separate mode still applies.
        profile.Charging.Enabled = false;
        Assert.Equal(mode == PlayerLedMode.Light ? 0b00100 : charging, Leds(ChargingState.Charging).Leds);

        (int Leds, bool IsNumber, bool ForCharging) Leds(ChargingState state)
        {
            var o = new OutputState();
            device.State.Charging = state;
            layer.Apply(device, o, 0);

            return (o.PlayerLeds, o.HasPlayerNumber, layer.HasChargingPlayerLeds);
        }
    }

    [Fact]
    public void DescribesCurrentLight()
    {
        var (l, c) = (new LightingSettings { Mode = LightMode.Fire }, new ChargingSettings());
        var vm = Create(l, c);
        Assert.Equal("lighting.Fire", vm.UsualState);
        Assert.Equal("lighting.Breathing", vm.ChargeState);
        Assert.Equal(Loc.F("lighting.LowBatteryState", 15), vm.LowBatteryState);
        Assert.Equal("lighting.Player1", vm.PlayerLedsState);

        vm.IsOn.Value = vm.ChargingEnabled.Value = vm.LowBatteryWarning.Value = false;
        vm.PlayerLeds.Value = (PlayerLedMode.Sparkle, 0);
        Assert.Equal("lighting.Off", vm.UsualState);
        Assert.Equal("emulation.Off", vm.ChargeState);
        Assert.Equal("emulation.Off", vm.LowBatteryState);
        Assert.Equal("lighting.Sparkle", vm.PlayerLedsState);

        Assert.Equal(("lighting.SameAsTheChargingEffect", false), (vm.ChargingLedsState, vm.CanPreviewCharging));
        vm.ChargingLeds.Value = PlayerLedMode.Running;
        Assert.Equal((true, true), (vm.UsesChargingLedSpeed, vm.CanPreviewCharging));
        Assert.False(vm.UsesChargingColors);
        vm.ChargingBatteryColor.Value = false;
        Assert.True(vm.UsesChargingColors);
    }

    [Fact]
    public void ShowsAndRemovesCover()
    {
        var profile = new DeviceProfile();
        var saved = 0;
        var gameLight = new Setting<bool>(
            () => profile.Emulation.UseGameLightbar, on => profile.Emulation.UseGameLightbar = on);
        var vm = new LightingViewModel(
            profile.Lighting,
            profile.Charging,
            new Setting<bool>(() => false, _ => { }),
            () => saved++,
            gameLight: gameLight);
        Assert.Equal("", vm.Cover);

        vm.LitBy = LightSource.Game;
        Assert.Equal(("lighting.CoveredByTheGame", "lighting.SourceGame"), (vm.Cover, vm.NowSource));
        vm.Uncover();
        Assert.Equal((false, true), (profile.Emulation.UseGameLightbar, profile.Charging.Enabled));

        vm.LitBy = LightSource.Charging;
        Assert.Equal(("lighting.CoveredByCharging", "lighting.ChargingEffect"), (vm.Cover, vm.NowSource));
        vm.Uncover();
        Assert.Equal((false, 1), (profile.Charging.Enabled, saved));
    }

    [Theory]
    [InlineData(FullChargeBehavior.SolidGreen, LightSource.Charged)]
    [InlineData(FullChargeBehavior.NormalLighting, LightSource.Usual)]
    public void FullChargeCoversOnlyWithOwnLight(FullChargeBehavior whenFull, LightSource source)
    {
        var profile = new DeviceProfile();
        profile.Charging.WhenFull = whenFull;
        // No reports arrive in between.
        using var device = new DualSenseDevice(new SilentHid());
        using var layer = new LightingLayer(device, () => profile);

        device.State.IsFullReport = true;
        device.State.Charging = ChargingState.Full;
        layer.Apply(device, new OutputState(), 0);

        Assert.Equal(source, layer.Source);
    }

    [Fact]
    public void PreviewIgnoresBattery()
    {
        var profile = new DeviceProfile();
        profile.Lighting.Color = new RgbColor(0, 80, 255);
        profile.Charging.Effect = ChargingEffect.BatteryColor;

        using var device = new DualSenseDevice(new SilentHid());
        using var layer = new LightingLayer(device, () => profile);
        const double inTheBlink = 0.1;

        Assert.Equal((0, 80, 255), Light(LightPreview.None));
        Assert.True(layer.IsNormal);
        Assert.Equal((0, 80, 255), Light(LightPreview.Normal));
        Assert.Equal((255, 0, 0), Light(LightPreview.LowBattery));
        Assert.False(layer.IsNormal);
        // One percent.
        Assert.Equal((255, 4, 0), Light(LightPreview.Charging));
        Assert.Equal(LightSource.Charging, layer.Source);

        profile.Lighting.LowBatteryWarning = profile.Charging.Enabled = false;
        Assert.Equal((0, 80, 255), Light(LightPreview.LowBattery));
        Assert.Equal((0, 80, 255), Light(LightPreview.Charging));
        Assert.Equal(LightSource.Usual, layer.Source);

        (int, int, int) Light(LightPreview preview)
        {
            var o = new OutputState();
            layer.Preview = preview;
            layer.Apply(device, o, inTheBlink);

            return (o.LightR, o.LightG, o.LightB);
        }
    }
}
