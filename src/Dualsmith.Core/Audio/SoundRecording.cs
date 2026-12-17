// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;

namespace Dualsmith.Core.Audio;

/// <summary>
/// Ring buffer with the last <see cref="MaxSeconds"/> seconds of the microphone. Single writer, multiple readers.
/// </summary>
internal sealed class SoundRecording
{
    public const int SampleRate = 48000, MaxSeconds = 15;
    private const int Max = SampleRate * MaxSeconds;
    private readonly List<short> _samples = [];

    public short[] Samples
    {
        get
        {
            lock (_samples)
            {
                return [.. _samples];
            }
        }
    }

    public void Add(ReadOnlySpan<short> block)
    {
        lock (_samples)
        {
            _samples.AddRange(block);
            if (_samples.Count > Max)
            {
                _samples.RemoveRange(0, _samples.Count - Max);
            }
        }
    }

    /// <summary>Copies the most recent samples, padded with silence at the start if there are not enough.</summary>
    public void Latest(Span<short> target)
    {
        lock (_samples)
        {
            var count = Math.Min(target.Length, _samples.Count);
            target.Clear();
            CollectionsMarshal.AsSpan(_samples)[^count..].CopyTo(target[^count..]);
        }
    }

    /// <summary>Wraps the samples in a WAV header.</summary>
    public static byte[] Wav(ReadOnlySpan<short> samples)
    {
        var data = MemoryMarshal.AsBytes(samples);
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write("RIFF"u8);
        w.Write(36 + data.Length);
        w.Write("WAVEfmt "u8);
        w.Write(16);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(SampleRate);
        w.Write(SampleRate * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write("data"u8);
        w.Write(data.Length);
        w.Write(data);

        return stream.ToArray();
    }
}
