// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Dualsmith.Core.Audio;
using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.Emulation;

/// <summary>
/// Audio devices of the virtual DualSense. The output has four channels, two for sound and two for the motors, which is
/// how games send haptics. The microphone has two identical channels. All streams are 48 kHz, 16 bit.
/// </summary>
public sealed class VirtualSoundCard : ISoundCard
{
    public const int Channels = 4;

    // The clocks of Windows and the controller differ, so some audio is buffered. Playback starts at Enough. Above
    // TooMuch the oldest data is dropped until Enough is left. Most is the limit if nobody reads.
    private const int Block = SoundReports.BlockSamples * Channels;
    private const int Enough = 5 * Block, TooMuch = 10 * Block, Max = 25 * Block;

    private const int
        MicrophoneFrame = SoundReports.FrameSamples,
        MicrophoneEnough = 5 * MicrophoneFrame,
        MicrophoneTooMuch = 12 * MicrophoneFrame;

    // Samples per millisecond.
    private const int MicrophonePacket = SoundReports.SampleRate / 1000;

    // The ids of the two feature units in the descriptor, and the requests of the USB audio class.
    private const byte OutputUnit = 2, MicrophoneUnit = 5, Mute = 1, Volume = 2;
    private const byte SetCurrent = 0x01, GetCurrent = 0x81, GetLowest = 0x82, GetHighest = 0x83, GetStep = 0x84;

    // Volume control in steps of 1/256 dB.
    private sealed class Control(short lowest, short highest, short step)
    {
        public readonly short Lowest = lowest, Highest = highest, Step = step;
        public volatile short Current = highest;
        public volatile bool Muted;
    }

    // -100 to 0 dB, and 0 to 48 dB like the real microphone.
    private readonly Control _output = new(-100 * 256, 0, 256), _input = new(0, 48 * 256, 0x7A);

    private readonly object _lock = new();
    private readonly List<short> _queue = [];
    private readonly MotorFilter _motors = new();
    private bool _collecting = true;
    private volatile bool _playing, _recording;
    private readonly GapCounter _soundGaps = new(), _microphoneGaps = new();

    public (int Sound, int Microphone) Gaps => (_soundGaps.Count, _microphoneGaps.Count);

    private readonly ConcurrentQueue<byte[]> _frames = new();
    private readonly List<short> _microphone = [];
    private readonly short[] _decoded = new short[MicrophoneFrame];
    private OpusDecoder? _opus;
    private bool _microphoneCollecting = true;
    private volatile bool _microphoneReopened;

    public bool IsPlaying => _playing;

    public event Action? Started;

    /// <summary>A program is recording from the microphone.</summary>
    public bool IsRecording => _recording;

    public event Action? RecordingChanged;

    /// <summary>Windows opened or closed the output.</summary>
    public void SetPlaying(bool on)
    {
        lock (_lock)
        {
            _queue.Clear();
            _collecting = true;
            _soundGaps.Clear();
        }

        _playing = on;
        if (on)
        {
            Started?.Invoke();
        }
    }

    /// <summary>Windows opened or closed the microphone.</summary>
    public void SetRecording(bool on)
    {
        if (_recording == on) return;

        if (on)
        {
            _microphoneReopened = true;
        }

        _recording = on;
        RecordingChanged?.Invoke();
    }

    /// <summary>Handles volume and mute requests. Null for unknown controls.</summary>
    public byte[]? Request(byte request, byte unit, byte selector, ReadOnlySpan<byte> data)
    {
        if ((unit switch { OutputUnit => _output, MicrophoneUnit => _input, _ => null }) is not { } control)
        {
            return null;
        }

        switch (request, selector)
        {
            case (GetCurrent, Mute): return [(byte)(control.Muted ? 1 : 0)];
            case (SetCurrent, Mute) when data.Length >= 1:
                control.Muted = data[0] != 0;
                return [];
            case (GetCurrent, Volume): return Bytes(control.Current);
            case (GetLowest, Volume): return Bytes(control.Lowest);
            case (GetHighest, Volume): return Bytes(control.Highest);
            case (GetStep, Volume): return Bytes(control.Step);
            case (SetCurrent, Volume) when data.Length >= 2:
                control.Current = Math.Clamp(
                    BinaryPrimitives.ReadInt16LittleEndian(data), control.Lowest, control.Highest);
                return [];
            default: return null;
        }

        static byte[] Bytes(short value) => [(byte)value, (byte)(value >> 8)];
    }

    /// <summary>Audio from Windows, four channels.</summary>
    public void Write(ReadOnlySpan<byte> data)
    {
        var samples = MemoryMarshal.Cast<byte, short>(data);
        lock (_lock)
        {
            _queue.AddRange(samples[..(samples.Length / Channels * Channels)]);
            if (_queue.Count > Max)
            {
                _queue.RemoveRange(0, _queue.Count - Enough);
            }
        }
    }

    /// <summary>Reads one block if enough data is buffered.</summary>
    public bool Read(Span<short> sound, Span<sbyte> motors, int behind = 0)
    {
        Span<short> block = stackalloc short[Block];
        lock (_lock)
        {
            // Keep the data that arrived while sending was blocked, otherwise there would be a second dropout right
            // after the first one.
            if (_queue.Count > TooMuch + behind * Block)
            {
                _queue.RemoveRange(0, _queue.Count - Enough - behind * Block);
            }

            if (_queue.Count < (_collecting ? Enough : Block))
            {
                if (!_collecting)
                {
                    _soundGaps.Empty();
                }

                _collecting = true;
                return false;
            }

            if (_collecting)
            {
                _soundGaps.Resume();
            }

            _collecting = false;
            CollectionsMarshal.AsSpan(_queue)[..Block].CopyTo(block);
            _queue.RemoveRange(0, Block);
        }

        // The Windows volume only affects the audible channels, not the motors. In units of 1/256 dB.
        var gain = _output.Muted || _output.Current == _output.Lowest ? 0 : Math.Pow(10, _output.Current / 256.0 / 20);
        for (var i = 0; i < SoundReports.BlockSamples; i++)
        {
            sound[i * 2] = (short)(block[i * Channels] * gain);
            sound[i * 2 + 1] = (short)(block[i * Channels + 1] * gain);
        }

        _motors.Convert(block, motors);
        return true;
    }

    /// <summary>Queues an Opus frame of the controller. Must not block the calling thread.</summary>
    public void AddMicrophone(ReadOnlySpan<byte> frame)
    {
        // Limit if nobody reads.
        const int max = 16;
        if (_recording && _frames.Count < max)
        {
            _frames.Enqueue(frame.ToArray());
        }
    }

    /// <summary>
    /// Fills one millisecond of microphone audio and returns its length in bytes. Always called on the same thread.
    /// </summary>
    public int ReadMicrophone(Span<byte> packet)
    {
        if (_microphoneReopened)
        {
            _microphoneReopened = false;
            // Left over from the previous session.
            _frames.Clear();
            _microphone.Clear();
            _microphoneCollecting = true;
            _microphoneGaps.Clear();
        }

        while (_frames.TryDequeue(out var frame))
        {
            _opus ??= new OpusDecoder(SoundReports.SampleRate, 1);
            _microphone.AddRange(_decoded.AsSpan(0, _opus.Decode(frame, _decoded)));
        }

        // The clocks of PC and controller differ slightly.
        if (_microphone.Count > MicrophoneTooMuch)
        {
            _microphone.RemoveRange(0, _microphone.Count - MicrophoneEnough);
        }

        // Two identical channels, so write every sample twice.
        var target = MemoryMarshal.Cast<byte, short>(packet)[..Math.Min(MicrophonePacket * 2, packet.Length / 4 * 2)];
        var count = target.Length / 2;
        target.Clear();

        if (_microphone.Count >= (_microphoneCollecting ? MicrophoneEnough : MicrophonePacket))
        {
            if (_microphoneCollecting)
            {
                _microphoneGaps.Resume();
            }

            _microphoneCollecting = false;
            // The controller has its own gain, so the maximum of the slider means unchanged.
            var gain = _input.Muted ? 0 : (double)_input.Current / _input.Highest;

            for (var i = 0; i < count; i++)
            {
                target[i * 2] = target[i * 2 + 1] = (short)(_microphone[i] * gain);
            }

            _microphone.RemoveRange(0, count);
        }
        else
        {
            if (!_microphoneCollecting)
            {
                _microphoneGaps.Empty();
            }

            _microphoneCollecting = true;
        }

        return target.Length * 2;
    }

    // Downsamples the motor channels from 48 kHz, 16 bit to the 3 kHz, 8 bit used over Bluetooth.
    private sealed class MotorFilter
    {
        private const int Step = SoundReports.SampleRate / SoundReports.VibrationRate, Taps = 128;
        private const double CutHz = 1200;
        private static readonly float[] Filter = LowPass();

        private readonly float[] _input = new float[(Taps + SoundReports.BlockSamples) * 2];

        // Without it, frequencies above 1.5 kHz would alias.
        private static float[] LowPass()
        {
            var f = new double[Taps];
            for (var i = 0; i < Taps; i++)
            {
                var x = i - (Taps - 1) / 2.0;
                var turn = 2 * Math.PI * x * CutHz / SoundReports.SampleRate;
                var w = 2 * Math.PI * x / Taps;
                // Same filter as in SoundEncoder. x is never 0, because the number of taps is even.
                f[i] = Math.Sin(turn) / turn * (0.42 + 0.5 * Math.Cos(w) + 0.08 * Math.Cos(2 * w));
            }

            var sum = f.Sum();
            return [.. f.Select(v => (float)(v / sum))];
        }

        public void Convert(ReadOnlySpan<short> block, Span<sbyte> motors)
        {
            // End of the previous block.
            _input.AsSpan(SoundReports.BlockSamples * 2).CopyTo(_input);
            for (var i = 0; i < SoundReports.BlockSamples; i++)
            {
                // Channels 3 and 4.
                _input[(Taps + i) * 2] = block[i * Channels + 2];
                _input[(Taps + i) * 2 + 1] = block[i * Channels + 3];
            }

            for (var n = 0; n < SoundReports.VibrationBytes / 2; n++)
            {
                float left = 0, right = 0;
                for (var i = 0; i < Taps; i++)
                {
                    left += Filter[i] * _input[((n + 1) * Step + i) * 2];
                    right += Filter[i] * _input[((n + 1) * Step + i) * 2 + 1];
                }

                motors[n * 2] = Small(left);
                motors[n * 2 + 1] = Small(right);
            }
        }

        // Converts 16 bits to 8.
        private static sbyte Small(float value) =>
            (sbyte)Math.Clamp(MathF.Round(value / 256), sbyte.MinValue, sbyte.MaxValue);
    }
}
