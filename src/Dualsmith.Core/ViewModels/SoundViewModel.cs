// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;

namespace Dualsmith.ViewModels;

public sealed class SoundViewModel : SettingsGroup
{
    /// <summary>
    /// Volume setting. The controller does not report its volume, so an unused slider shows that it is unknown.
    /// </summary>
    public sealed record Volume(Setting<double> Level, Func<double?> Stored)
    {
        public string Text => Stored() is { } v ? $"{v * 100:0}%" : Loc.T("sound.NotChanged");
    }

    public static readonly (AudioOutput, string)[] Outputs =
    [
        (AudioOutput.Default, "sound.Default"), (AudioOutput.Headphones, "common.Headphones"),
        (AudioOutput.Speaker, "sound.ControllerSpeaker"),
        (AudioOutput.Both, "sound.HeadphonesAndSpeaker"),
    ];

    public static readonly (MuteLed, string)[] MuteLeds =
    [
        (MuteLed.Off, "common.Off"), (MuteLed.On, "sound.LightOn"), (MuteLed.Breathing, "sound.Pulsing")
    ];

    public bool IsBluetooth { get; }
    public Volume Headphones { get; }
    public Volume Speaker { get; }
    public Volume Microphone { get; }
    public Setting<AudioOutput> Output { get; }
    public Setting<bool> PcSound { get; }
    public Setting<string?> Source { get; }
    public Setting<bool> MuteButton { get; }
    public Setting<MuteLed> MuteLight { get; }

    public string HeadphonesState { get; private set => SetProperty(ref field, value); } = "-";
    public string HeadsetState { get; private set => SetProperty(ref field, value); } = "-";
    public string MicrophoneState { get; private set => SetProperty(ref field, value); } = "-";

    public SoundViewModel(AudioSettings a, LightingSettings l, bool bluetooth, Action save) : base(save)
    {
        IsBluetooth = bluetooth;

        Volume Of(Func<double?> read, Action<double> write) => new(Edit(() => read() ?? 0.5, write), read);

        Headphones = Of(() => a.Headphones, v => a.Headphones = v);
        Speaker = Of(() => a.Speaker, v => a.Speaker = v);
        Microphone = Of(() => a.Microphone ?? 1, v => a.Microphone = v);
        Output = Edit(() => a.Output, v => a.Output = v);
        PcSound = Edit(() => a.PcSoundOverBluetooth, v => a.PcSoundOverBluetooth = v);
        Source = Edit(() => a.SoundSource, v => a.SoundSource = v);
        MuteButton = Edit(() => l.MuteButtonToggles, v => l.MuteButtonToggles = v);
        MuteLight = Edit(() => l.MuteLed, v => l.MuteLed = v);
    }

    /// <summary>Options of a device setting. A selected device that is currently missing stays in the list.</summary>
    public static (string?, string)[] Devices(IEnumerable<(string Id, string Name)> found, string none, string? chosen)
    {
        var all = found.Select(d => ((string?)d.Id, d.Name)).Prepend((null, none)).ToList();
        if (chosen != null && all.All(d => d.Item1 != chosen))
        {
            all.Add((chosen, "sound.DeviceIsNotConnected"));
        }

        return [.. all];
    }

    public void Update(InputState s, bool micMuted)
    {
        HeadphonesState = !s.IsFullReport ? "-"
            : s.HeadphonesPlugged ? "sound.HeadphonesConnected"
            : "sound.HeadphonesNotConnected";
        HeadsetState = !s.IsFullReport ? "-"
            : s.MicPlugged ? "sound.MicrophoneConnected"
            : "sound.MicrophoneNotConnected";
        MicrophoneState = micMuted ? "sound.MicrophoneOff" : "sound.MicrophoneOn";
    }
}
