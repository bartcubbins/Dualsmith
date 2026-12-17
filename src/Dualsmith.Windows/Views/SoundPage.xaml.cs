// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Platform;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>Headphones, speaker and microphone of the controller.</summary>
public sealed partial class SoundPage : DevicePage
{
    private SoundViewModel Vm { get; }
    private SoundTestViewModel Test { get; }

    private MicrophoneProblem? Problem =>
        Vm.IsBluetooth ? AppPlatform.Current.Sound.BluetoothMicrophoneProblem : null;

    internal SoundPage(PageFrame frame, DeviceContext ctx) : base(frame, ctx)
    {
        Vm = new SoundViewModel(
            ctx.Profile.Audio, ctx.Profile.Lighting, ctx.Device.IsBluetooth, ctx.Control.SettingsChanged);
        Test = ctx.CreateSoundTest();
        InitializeComponent();
        State.Set("common.Connection", Vm.IsBluetooth ? "Bluetooth" : "USB");
        Ui.Bind(Vm, nameof(Vm.HeadphonesState), () => State.Set("common.Headphones", Vm.HeadphonesState));
        Ui.Bind(Vm, nameof(Vm.HeadsetState), () => State.Set("common.HeadsetMicrophone", Vm.HeadsetState));
        Ui.Bind(Vm, nameof(Vm.MicrophoneState), () => State.Set("sound.Microphone", Vm.MicrophoneState));
        RightNow.Hint = Vm.IsBluetooth
            ? "sound.WindowsShowsNoControllerOverBluetooth"
            : "sound.ToPlaySoundOnTheController";

        if (Vm.IsBluetooth)
        {
            ShowDevices();
        }
        else
        {
            ArrangeForCable();
        }
    }

    // Without the Bluetooth card, the test moves to the right column and the microphone to the left.
    private void ArrangeForCable()
    {
        RightSide.Children.Remove(OverBluetooth);
        RightSide.Children.Remove(Mute);
        RightSide.RowDefinitions.RemoveAt(0);
        LeftSide.Children.Remove(Check);
        LeftSide.Children.Add(Mute);
        RightSide.Children.Add(Check);
        Grid.SetRow(RightNow, 0);
        Grid.SetRow(Check, 1);
        Grid.SetRow(Mute, 1);
    }

    // Listing the audio devices takes a moment, so it is done after the page has loaded.
    private async void ShowDevices()
    {
        List<(string, string)> found;
        try
        {
            found = await AppPlatform.Current.Sound.Outputs();
        }
        catch (Exception)
        {
            // The current selection is still shown.
            found = [];
        }

        Source.Items = SoundViewModel.Devices(found, "sound.DefaultOutput", Vm.Source.Value);
        Source.Setting = Vm.Source;
        Source.Visibility = Visibility.Visible;
    }

    private void TestHaptics(object sender, RoutedEventArgs e) => Context.Control.Vibrate(true);

    private bool HasSettings { get; } = DesktopSettings.Sound != null;

    private void OpenSoundSettings(object sender, RoutedEventArgs e) => DesktopSettings.Sound?.Open();

    public override void RefreshSettings() => Vm.Refresh();

    protected internal override void OnLeave()
    {
        Test.Dispose();
        Context.Control.Vibrate(false);
    }

    protected internal override void OnFrame(InputState s)
    {
        Vm.Update(s, Context.Lighting.MicMuted);
        if (Context.Gaps is { } gaps)
        {
            State.Set(
                "sound.Gaps",
                Loc.F("sound.GapsOfWindowsSendingMicrophone", gaps.Windows, gaps.Sending, gaps.Microphone));
        }

        Test.Tick();
    }

    protected internal override void OnSmoothFrame(InputState s) => Bars.Follow(Test.Bands());
}
