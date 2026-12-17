// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;

namespace Dualsmith.Core.Audio;

/// <summary>Splits audio into logarithmic frequency bands for the equaliser.</summary>
public sealed class Spectrum
{
    public const int Size = 2048, BandCount = 24;
    // Hz and dB.
    private const double Lowest = 100, Highest = 16000, Floor = -75, Ceiling = -15;

    private readonly Complex[] _data = new Complex[Size];
    private readonly short[] _samples = new short[Size];

    /// <summary>Level of each band, 0..1.</summary>
    public double[] Bands { get; } = new double[BandCount];

    /// <summary>Fill this before calling <see cref="Update"/>.</summary>
    public Span<short> Samples => _samples;

    internal static int GetBand(double frequency) =>
        (int)(BandCount * Math.Log(frequency / Lowest) / Math.Log(Highest / Lowest));

    public void Update(int sampleRate)
    {
        // The Hann window reduces spectral leakage.
        for (var i = 0; i < Size; i++)
        {
            _data[i] = _samples[i] / 32768.0 * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / Size));
        }

        Transform(_data);
        for (var band = 0; band < BandCount; band++)
        {
            var from = Bin(band, sampleRate);
            var to = Math.Max(from + 1, Bin(band + 1, sampleRate));
            var loudest = 0.0;

            for (var i = from; i < to; i++)
            {
                loudest = Math.Max(loudest, _data[i].Magnitude);
            }

            var decibels = 20 * Math.Log10(loudest * 4 / Size + 1e-9);
            Bands[band] = Math.Clamp((decibels - Floor) / (Ceiling - Floor), 0, 1);
        }
    }

    private static int Bin(int band, int sampleRate) =>
        (int)Math.Round(Lowest * Math.Pow(Highest / Lowest, (double)band / BandCount) * Size / sampleRate);

    // In-place radix-2 FFT.
    private static void Transform(Complex[] a)
    {
        for (int i = 1, j = 0; i < a.Length; i++)
        {
            var bit = a.Length >> 1;
            for (; (j & bit) != 0; bit >>= 1)
            {
                j ^= bit;
            }

            j ^= bit;
            if (i < j)
            {
                (a[i], a[j]) = (a[j], a[i]);
            }
        }

        for (var length = 2; length <= a.Length; length *= 2)
        {
            var step = Complex.FromPolarCoordinates(1, -2 * Math.PI / length);
            for (var start = 0; start < a.Length; start += length)
            {
                var turn = Complex.One;
                for (var i = start; i < start + length / 2; i++)
                {
                    var even = a[i];
                    var odd = a[i + length / 2] * turn;
                    a[i] = even + odd;
                    a[i + length / 2] = even - odd;
                    turn *= step;
                }
            }
        }
    }
}
