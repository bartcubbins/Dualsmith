// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.Audio;

/// <summary>Resamples blocks from 512 to 480 samples and encodes them with Opus.</summary>
public sealed class SoundEncoder
{
    // 512 : 480 = 16 : 15, so there are only 15 different phases, each with its own filter. Taps is the number of input
    // samples per output sample.
    private const int
        Step = 16,
        Phases = 15,
        Taps = 32,
        Block = SoundReports.BlockSamples,
        Frame = SoundReports.FrameSamples;

    private static readonly float[][] Filters = [.. Enumerable.Range(0, Phases).Select(Filter)];

    private readonly OpusEncoder _opus = new(
        SoundReports.SampleRate, 2, OpusUse.LowDelay, SoundReports.FrameBytes, complexity: 4);

    private readonly float[] _input = new float[(Taps + Block) * 2], _output = new float[Frame * 2];

    // A low-pass filter with a fractional delay, which prevents aliasing.
    private static float[] Filter(int phase)
    {
        // Slightly below the Nyquist frequency of the lower rate.
        const double cut = (double)Phases / Step * 0.96;
        var f = new double[Taps];

        for (var i = 0; i < Taps; i++)
        {
            var x = i - (Taps / 2 - 1) - (double)phase / Phases;
            // Windowed sinc filter (Blackman).
            var sinc = x == 0 ? 1 : Math.Sin(Math.PI * x * cut) / (Math.PI * x * cut);
            var w = Math.PI * x / (Taps / 2);
            f[i] = sinc * (0.42 + 0.5 * Math.Cos(w) + 0.08 * Math.Cos(2 * w));
        }

        // Normalises the gain to 1.
        var sum = f.Sum();
        return [.. f.Select(v => (float)(v / sum))];
    }

    /// <summary>Stereo in, stereo out. Public for the tests.</summary>
    public ReadOnlySpan<float> Resample(ReadOnlySpan<short> block)
    {
        // End of the previous block.
        _input.AsSpan(Block * 2).CopyTo(_input);
        for (var i = 0; i < Block * 2; i++)
        {
            _input[Taps * 2 + i] = block[i] / 32768f;
        }

        for (var n = 0; n < Frame; n++)
        {
            var (at, phase) = Math.DivRem(n * Step, Phases);
            var filter = Filters[phase];
            float left = 0, right = 0;

            for (var i = 0; i < Taps; i++)
            {
                left += filter[i] * _input[(at + i) * 2];
                right += filter[i] * _input[(at + i) * 2 + 1];
            }

            _output[n * 2] = left;
            _output[n * 2 + 1] = right;
        }

        return _output;
    }

    public byte[] Encode(ReadOnlySpan<short> block) => _opus.Encode(Resample(block));
}
