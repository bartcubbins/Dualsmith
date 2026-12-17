// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.Audio;

/// <summary>Quiet melody for testing the speaker, more pleasant than the built-in 1 kHz tone.</summary>
public static class Melody
{
    public const int SampleRate = 48000;
    private const double NoteSeconds = 0.45, Loudest = 0.4;

    // Broken chords C, Am, F, G, C in semitones from A4. The small speaker can hardly play anything lower than A4.
    private static readonly int[] Notes = [3, 7, 10, 15, 0, 3, 7, 12, 8, 12, 15, 12, 10, 14, 17, 14, 15, 10, 7, 3];

    /// <summary>Stereo with identical channels: the controller may use either one for the speaker.</summary>
    public static short[] Samples()
    {
        var mono = new double[(int)((Notes.Length * NoteSeconds + 1) * SampleRate)];
        for (var n = 0; n < Notes.Length; n++)
        {
            var frequency = 440 * Math.Pow(2, Notes[n] / 12.0);
            var start = (int)(n * NoteSeconds * SampleRate);
            for (var i = start; i < mono.Length; i++)
            {
                // Music box sound: soft attack, quiet overtones and a long decay.
                var t = (double)(i - start) / SampleRate;
                var turn = 2 * Math.PI * frequency * t;
                mono[i] +=
                    (1 - Math.Exp(-t / 0.008)) * Math.Exp(-t / 0.35) * (Math.Sin(turn)
                        + 0.2 * Math.Sin(2 * turn)
                        + 0.05 * Math.Sin(3 * turn));
            }
        }

        var scale = Loudest * short.MaxValue / mono.Max(Math.Abs);
        var samples = new short[mono.Length * 2];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = (short)(mono[i / 2] * scale);
        }

        return samples;
    }
}
