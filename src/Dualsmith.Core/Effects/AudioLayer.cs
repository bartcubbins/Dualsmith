// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Effects;

/// <summary>
/// Volume and audio routing. Unchanged settings are not sent, except for the microphone volume, which may be zero in
/// the controller.
/// </summary>
public sealed class AudioLayer(Func<AudioSettings> settings) : IOutputLayer
{
    private bool _pathChanged;

    /// <summary>Output of the running sound test, or null.</summary>
    public AudioPath? TestPath { get; set; }

    /// <summary>Audio is being streamed over Bluetooth, so only the app can change the volume.</summary>
    public bool Streaming { get; set; }

    /// <summary>Whether Bluetooth audio goes to the headphones. The default is yes if they are plugged in.</summary>
    public bool UsesHeadphones(bool plugged) => (TestPath, settings().Output) switch
    {
        ({ } test, _) => test != AudioPath.Speaker,
        (_, AudioOutput.Default) => plugged,
        (_, var output) => output != AudioOutput.Speaker,
    };

    public int Priority => 0;

    public void Apply(DualSenseDevice device, OutputState o, double timeSeconds)
    {
        var a = settings();
        o.HeadphoneVolume = a.Headphones;
        o.SpeakerVolume = a.Speaker;
        o.MicVolume = a.Microphone ?? 1;
        o.AudioPath = Path(a.Output);
        if (TestPath == null && !Streaming) return;

        // The default is the middle position, even if the controller reports zero.
        if (TestPath is { } test)
        {
            o.AudioPath = test;
        }
        else if (a.Output == AudioOutput.Default)
        {
            o.AudioPath = UsesHeadphones(device.State.HeadphonesPlugged) ? AudioPath.Headphones : AudioPath.Speaker;
        }

        o.NoiseCanceling = Streaming;
        o.HeadphoneVolume ??= 0.5;
        o.SpeakerVolume ??= 0.5;
        _pathChanged = true;
    }

    public AudioPath? Path(AudioOutput output)
    {
        // The controller remembers the last output, so "default" has to be set explicitly.
        if (output == AudioOutput.Default) return _pathChanged ? AudioPath.Headphones : null;

        _pathChanged = true;
        return output switch
        {
            AudioOutput.Speaker => AudioPath.Speaker,
            AudioOutput.Both => AudioPath.Both,
            _ => AudioPath.Headphones
        };
    }
}
