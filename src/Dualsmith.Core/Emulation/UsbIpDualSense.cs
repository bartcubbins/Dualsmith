// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Audio;
using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.Emulation;

/// <summary>Virtual USB DualSense backed by a Bluetooth one, including triggers, audio and microphone.</summary>
internal sealed class UsbIpDualSense : UsbIpPad
{
    private readonly DualSenseDevice _source;
    private readonly VirtualDualSense _usb;
    private readonly object _microphoneLock = new();
    private GameOutput _output = new();
    private byte _number;
    private bool _listens, _disposed;

    public override ISoundCard? SoundCard => _usb.Sound;

    public UsbIpDualSense(DualSenseDevice source) : this(
        source,
        // Read in advance, because Bluetooth responses are slow and the host has short timeouts.
        new VirtualDualSense(VirtualDualSense.ReadFeatures(source.GetFeature), source.IsBluetooth)) { }

    private UsbIpDualSense(DualSenseDevice source, VirtualDualSense usb) : base(usb)
    {
        (_source, _usb) = (source, usb);

        // Enabling the microphone writes to the controller, which is too slow for the thread that answers the system.
        if (usb.Sound is { } sound)
        {
            sound.RecordingChanged += () => Task.Run(FollowMicrophone);
        }
    }

    // The controller only sends microphone audio while an app is recording.
    private void FollowMicrophone()
    {
        lock (_microphoneLock)
        {
            var wanted = !_disposed && _usb.Sound is { IsRecording: true };
            if (wanted == _listens) return;

            _listens = wanted;
            if (wanted)
            {
                _source.MicrophoneReceived += _usb.Sound!.AddMicrophone;
            }
            else
            {
                _source.MicrophoneReceived -= _usb.Sound!.AddMicrophone;
            }
        }
    }

    protected override PadFeedback ParseOutput(byte[] output)
    {
        _output = _output.Merge(output);
        return new PadFeedback(_output.Rumble.Strong, _output.Rumble.Weak, null, null, _output);
    }

    public override void Submit(VirtualState mapped, InputState source, ImuCalibration? imu)
    {
        if (!source.IsFullReport) return;

        var report = VirtualDualSense.InputReport(
            _source.LastRawReport.AsSpan(_source.IsBluetooth ? 2 : 1), mapped, _number++);
        _usb.Remember(report);
        Send(report, source);
    }

    public override void Dispose()
    {
        base.Dispose();
        lock (_microphoneLock)
        {
            _disposed = true;
        }

        FollowMicrophone();
    }
}
