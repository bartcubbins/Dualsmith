// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.Audio;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;

namespace Dualsmith.Views;

/// <summary>Lighting with one tab per situation, each with a preview, effects and their settings.</summary>
public sealed partial class LightingPage : DevicePage
{
    // Tab indexes.
    private const int Normal = 0, Charging = 1, Player = 2;

    // Preserved while the app runs.
    private static int _lastPart;

    // Only for the preview on the page.
    private readonly LightingLayer _picture;

    private LightingViewModel Vm { get; }

    // True while the player LEDs for charging are being edited.
    private bool AreChargingLeds => Parts.Chosen == Player && LedTimes.Chosen == 1;

    // The light shown on the page.
    private LightPreview Light => Parts.Chosen != Charging && !AreChargingLeds ? LightPreview.Normal
        : Vm.PreviewLowBattery.Value ? LightPreview.LowBattery
        : LightPreview.Charging;

    public override bool NeedsSticks => Vm.Mode.Value == LightMode.Stick;
    protected internal override int MaxFps => 60;

    internal LightingPage(PageFrame frame, DeviceContext ctx) : base(frame, ctx)
    {
        _picture = new LightingLayer(ctx.Device, () => ctx.Shown) { Music = MusicMeter.GetLevels };
        Vm = ctx.CreateReadOnlyLighting();
        InitializeComponent();

        var (light, charging) = (ctx.Shown.Lighting, ctx.Shown.Charging);
        Effects.Show(EffectSet.Usual(Vm, light), Vm);
        ChargingEffects.Show(EffectSet.WhileCharging(Vm, light, charging), Vm);
        PlayerEffects.Show(EffectSet.PlayerLights(Vm, light), Vm);
        ChargingPlayerEffects.Show(EffectSet.PlayerLightsWhileCharging(Vm, light, charging), Vm);

        // Selecting an effect turns the light on.
        Ui.Bind(Vm, "", Vm.IsOn.Refresh);
        Ui.Bind(Vm, "", ShowChosen);

        foreach (var (name, isOn) in Vm.CustomLeds)
        {
            OwnLeds.Children.Add(Ui.Check(name, isOn));
        }

        if (Vm.HasPairedLeds)
        {
            PlayerLights.Hint = "lighting.TheLightsWorkInPairs";
        }

        // The controller shows the active profile while a draft is being edited.
        ForTheController.Visibility = ShowLowBattery.Visibility = VisibleIf.Not(ctx.Draft != null);
        // Guides always start with the first tab.
        Parts.Chosen = IsDemo ? Normal : _lastPart;
        ShowPart();
    }

    private void SelectPart(int part)
    {
        if (!IsDemo)
        {
            _lastPart = part;
        }

        ShowAnotherPart();
    }

    private void ChangeLedTime(int time) => ShowAnotherPart();

    private void ShowAnotherPart()
    {
        // The preview belongs to the previous section.
        StopPreview();
        RefreshPreviews();
        ShowPart();
    }

    private void ShowPart()
    {
        var part = Parts.Chosen;
        for (var i = 0; i < PartSettings.Children.Count; i++)
        {
            PartEffects.Children[i].Visibility = PartSettings.Children[i].Visibility = VisibleIf.Not(i != part);
        }

        PlayerEffects.Visibility = LedSpeed.Visibility = UsualLeds.Visibility = VisibleIf.Not(AreChargingLeds);
        ChargingPlayerEffects.Visibility = ChargingLedSpeed.Visibility = VisibleIf.Not(!AreChargingLeds);
        ShowCharging.Visibility = VisibleIf.Not(part != Charging && !AreChargingLeds);
        Covered.Visibility = VisibleIf.Not(part != Normal || IsDemo);
        ShowChosen();
    }

    private void ShowChosen() => Chosen.Text = Loc.State(Parts.Chosen switch
    {
        Charging => Vm.PreviewLowBattery.Value ? Vm.LowBatteryState : Vm.ChargeState,
        Player => AreChargingLeds ? Vm.ChargingLedsState : Vm.PlayerLedsState,
        _ => Vm.UsualState
    });

    // The controller can only show one preview at a time, so the buttons exclude each other.
    private void SwitchPreview(object sender, RoutedEventArgs e)
    {
        RefreshPreviews();
        ShowChosen();
    }

    private void RefreshPreviews()
    {
        Vm.PreviewCharging.Refresh();
        Vm.PreviewLowBattery.Refresh();
    }

    private void StopPreview() => Context.Control.Show(LightPreview.None);

    private static double Strength(bool isOn) => isOn ? 1 : 0.45;

    private string Now(string source, string color, string leds)
    {
        var where = Context.Draft == null ? "lighting.OnTheControllerNow" : "lighting.InThisProfile";
        return $"{Loc.TitleWithColon(where)}{Loc.T(source)}, {color}   {leds}";
    }

    private void Uncover(object sender, RoutedEventArgs e)
    {
        Vm.Uncover();
        Context.Device.RequestOutput();
    }

    private void RestoreLight(object sender, RoutedEventArgs e) => Context.Control.ResetLight();

    public override void RefreshSettings() => Vm.Refresh();

    protected internal override void OnLeave()
    {
        StopPreview();
        _picture.Dispose();
    }

    // The light for the selected section, regardless of the battery state.
    private byte[] GetReport(LightPreview preview)
    {
        var o = new OutputState();
        _picture.Preview = preview;
        _picture.Apply(Context.Device, o, Environment.TickCount64 / 1000.0);

        return OutputReportBuilder.Build(o, false, 0, Context.Device.VibrationV2, false);
    }

    // True if the controller currently shows this light, so both must change together.
    private bool IsReal(LightPreview light)
    {
        var real = Context.Lighting;
        return Context.Draft == null
            && (light == LightPreview.Normal
                ? real.Preview == LightPreview.None && real.IsNormal && Context.LightSource == LightSource.Usual
                : real.Preview == light);
    }

    protected internal override void OnSmoothFrame(InputState s)
    {
        var light = Light;
        Pad.Update(Context, s, IsReal(light) ? Context.Device.LastOutputReport : GetReport(light));
    }

    protected internal override void OnFrame(InputState s)
    {
        if (Context.Draft == null)
        {
            Vm.LitBy = Context.LightSource;
            Vm.Update(Context.Device.LastOutputReport, Context.Lighting.HasChargingPlayerLeds);
        }
        else
        {
            Vm.Update(GetReport(LightPreview.Normal));
        }

        if (App.Window is { IsMinimized: true }) return;

        switch (Parts.Chosen)
        {
            case Normal: Effects.Update(Vm.IsOn.Value); break;
            case Charging: ChargingEffects.Update(Vm.ChargingEnabled.Value); break;
            case Player: (AreChargingLeds ? ChargingPlayerEffects : PlayerEffects).Update(); break;
        }
    }
}
