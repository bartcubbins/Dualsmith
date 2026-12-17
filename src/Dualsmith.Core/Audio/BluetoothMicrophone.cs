// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.Audio;

/// <summary>
/// Microphone of a controller connected by Bluetooth. Windows does not expose it, so the app decodes the audio itself.
/// </summary>
public sealed class BluetoothMicrophone : IMicrophone
{
    private readonly DualSenseDevice _device;
    private readonly OpusDecoder _opus = new(SoundReports.SampleRate, 1);
    private readonly short[] _frame = new short[SoundReports.FrameSamples];
    private readonly SoundRecording _recording = new();
    private long _last;

    private BluetoothMicrophone(DualSenseDevice device)
    {
        _device = device;
        device.MicrophoneReceived += OnFrame;
    }

    /// <exception cref="InvalidOperationException">It has to stay off, the message is for the user.</exception>
    public static BluetoothMicrophone Open(DualSenseDevice device)
    {
        var microphone = new BluetoothMicrophone(device);
        if (device.IsMicrophoneOn) return microphone;

        microphone.Dispose();
        throw new InvalidOperationException("sound.MicrophoneStaysOff");
    }

    public bool HasData { get; private set; }

    public bool Failed => HasData && Stopwatch.GetElapsedTime(Interlocked.Read(ref _last)).TotalSeconds > 1;

    public short[] Samples => _recording.Samples;

    public void Latest(Span<short> target) => _recording.Latest(target);

    // Called on the input thread.
    private void OnFrame(ReadOnlySpan<byte> frame)
    {
        var count = _opus.Decode(frame, _frame);
        // Corrupted.
        if (count == 0) return;

        _recording.Add(_frame.AsSpan(0, count));
        Interlocked.Exchange(ref _last, Stopwatch.GetTimestamp());
        HasData = true;
    }

    public void Dispose() => _device.MicrophoneReceived -= OnFrame;
}
