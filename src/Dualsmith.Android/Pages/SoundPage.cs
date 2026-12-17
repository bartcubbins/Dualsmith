// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Views;
using Dualsmith.Core;
using Dualsmith.Core.Audio;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Remote;
using Dualsmith.ViewModels;
using Google.Android.Material.Button;

namespace Dualsmith.Droid;

internal sealed class SoundPage(RemoteClient client) : Page(client)
{
    private SoundViewModel _vm = null!;
    private MaterialButton _speaker = null!, _headphones = null!;

    protected override bool IsLive => false;

    public override View Build()
    {
        var vm = _vm = new SoundViewModel(
            Profile.Audio,
            Profile.Lighting,
            Client.Pad?.IsBluetooth == true,
            Edited(nameof(Profile.Audio), nameof(Profile.Lighting)));
        var now = new InfoList();
        Ui.Bind(vm, () =>
        {
            now.Set("common.Headphones", vm.HeadphonesState);
            now.Set("common.HeadsetMicrophone", vm.HeadsetState);
            now.Set("sound.Microphone", vm.MicrophoneState);
        });
        var bluetooth = Ui.Group(
            Ui.Experimental("sound.SoundOverBluetooth"),
            Ui.Toggle("sound.PlayTheSoundOfThePc", vm.PcSound, "sound.BluetoothQuality"));
        bluetooth.Visible(vm.IsBluetooth);
        _speaker = Ui.Button("sound.ToneOnTheSpeaker", () => Play(TestTone.Speaker));
        _headphones = Ui.Button("sound.ToneInTheHeadphones", () => Play(TestTone.Headphones));
        StateChanged();

        return Ui.Groups(
            bluetooth,
            Ui.Group("sound.ControllerVolume",
                Volume("common.Headphones", vm.Headphones),
                Volume("sound.ControllerSpeaker", vm.Speaker),
                Volume("sound.ControllerMicrophone", vm.Microphone),
                Ui.Combo("sound.SoundOutput", SoundViewModel.Outputs, vm.Output)),
            Ui.Group("sound.SoundTest",
                new Segment(Ui.Stack(Ui.Columns(_speaker, _headphones), Ui.Note("sound.MoveTheVolumeWhileTheTone")))),
            Ui.Group("sound.Microphone",
                Ui.Toggle("sound.TheMuteButtonMutesTheMicrophone", vm.MuteButton),
                Ui.Combo("sound.LightWhenThisIsOff", SoundViewModel.MuteLeds, vm.MuteLight)),
            Ui.Group("common.RightNow", now));
    }

    private static Segment Volume(string name, SoundViewModel.Volume v) =>
        Ui.Slider(name, 0, 1, 0.01, v.Level, _ => v.Text);

    // Pressing the same button again stops the sound.
    private void Play(TestTone tone) =>
        Client.Send(new FromPhone { Tone = Client.State.Tone == tone ? TestTone.Off : tone });

    public override void StateChanged()
    {
        var tone = Client.State.Tone;
        _speaker.Text = Loc.T(tone == TestTone.Speaker ? "sound.Stop" : "sound.ToneOnTheSpeaker");
        _headphones.Text = Loc.T(tone == TestTone.Headphones ? "sound.Stop" : "sound.ToneInTheHeadphones");
    }

    public override void Refresh() => _vm.Refresh();

    public override void Frame(InputState s) => _vm.Update(s, Client.State.MicMuted);

    public override void Close()
    {
        if (Client.State.Tone != TestTone.Off)
        {
            Client.Send(new FromPhone { Quiet = true });
        }

        base.Close();
    }
}
