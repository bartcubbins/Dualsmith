// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.Audio;

/// <summary>Settings of <see cref="SoundHaptics"/>.</summary>
/// <param name="Strength">1 = default.</param>
/// <param name="Sensitivity">0..1. At 0 only the loudest sounds are felt, at 1 quiet ones too.</param>
public readonly record struct HapticsFeel(double Strength, double Sensitivity);

/// <summary>
/// Generates haptics from game audio. Only reacts to shots, impacts and explosions: sudden sounds with low frequencies
/// that are among the loudest of the last minute. This excludes voices, footsteps and menu clicks. During a hit, the
/// low frequencies are passed on to the motors together with a short thump, since a gunshot has little low-frequency
/// content.
/// </summary>
public sealed class SoundHaptics
{
    private const int Step = SoundReports.SampleRate / SoundReports.VibrationRate;

    private readonly Side _left = new(), _right = new();

    /// <param name="block">48 kHz stereo.</param>
    /// <param name="motors">Alternating samples for the left and right motor, one for every 16 input samples.</param>
    public void Convert(ReadOnlySpan<short> block, HapticsFeel feel, Span<sbyte> motors)
    {
        for (var i = 0; i < motors.Length / 2; i++)
        {
            var part = block.Slice(i * Step * 2, Step * 2);
            motors[i * 2] = _left.Next(part, feel);
            motors[i * 2 + 1] = _right.Next(part[1..], feel);
        }
    }

    // State per channel, so that a hit on the left is felt on the left.
    private sealed class Side
    {
        private const double
            DeepHz = 100,       // below the human voice
            LowHz = 200,        // gunshots contain energy below this, clicks do not
            MinLow = 0.04,      // share of the total energy
            Quietest = 0.4,     // minimum reference level, so that quiet games are not amplified
            LoudSeconds = 60,   // how long a loud sound raises the reference level
            LoudRange = 0.2,    // from the threshold to full strength, relative to the reference level
            DeepRise = 1.6,     // minimum increase over the previous level
            DeepJump = 0.3,     // or minimum absolute increase, relative to the loudest sound
            SharpJump = 0.3,    // same for sounds with little bass, since voices rise more slowly than gunshots
            HitSeconds = 0.08,  // decay time of a hit
            DeepThump = 65, SharpThump = 140, // Hz
            Max = 110, Min = 3; // of 127, less is not noticeable

        private readonly DeepFilter _filter = new(DeepHz), _lowFilter = new(LowHz);
        private readonly Follower _deep = new(0.003, 0.04), _deepUsual = new(0.5, 0.5);
        private readonly Follower _all = new(0.001, 0.03), _low = new(0.001, 0.03);
        private readonly DelayLine _deepBefore = new(0.02), _allBefore = new(0.01);
        private readonly double _loudFades = Fading(LoudSeconds), _hitFades = Fading(HitSeconds);
        private double _loud = Quietest, _hit, _turn, _thump = DeepThump;

        /// <param name="part">Samples of this channel are at every second position.</param>
        public sbyte Next(ReadOnlySpan<short> part, HapticsFeel feel)
        {
            double deep = 0, low = 0, all = 0;
            for (var i = 0; i < Step; i++)
            {
                var x = part[i * 2] / 32768.0;
                deep = _filter.Next(x);
                low = _lowFilter.Next(x);
                all = Math.Max(all, Math.Abs(x));
            }

            var (deepNow, lowNow, allNow) = (_deep.Next(Math.Abs(deep)), _low.Next(Math.Abs(low)), _all.Next(all));
            _loud = Math.Max(Quietest, Math.Max(allNow, _loud * _loudFades));

            var deepHit = Math.Max(
                (deepNow - DeepRise * _deepUsual.Next(deepNow)) / _loud * 2,
                ((deepNow - _deepBefore.Next(deepNow)) / _loud - DeepJump) * 2);
            var sharpHit = ((allNow - _allBefore.Next(allNow)) / _loud - SharpJump) * 1.6;
            var tooQuiet = (1 - LoudRange) * (1 - feel.Sensitivity);
            var isLoud = Math.Clamp((allNow / _loud - tooQuiet) / LoudRange, 0, 1);
            var isLow = lowNow > MinLow * allNow;
            Strike(
                isLow ? Math.Clamp(Math.Max(deepHit, sharpHit), 0, 1) * isLoud : 0,
                deepHit > sharpHit ? DeepThump : SharpThump);

            _turn += 2 * Math.PI * _thump / SoundReports.VibrationRate;
            var body = deep / _loud * 1.5 * Math.Min(1, _hit * 1.5);
            var wave = Math.Tanh((body + _hit * Math.Sin(_turn)) * feel.Strength) * Max;

            return Math.Abs(wave) < Min ? (sbyte)0 : (sbyte)wave;
        }

        private void Strike(double hit, double hz)
        {
            _hit *= _hitFades;
            if (hit <= _hit) return;

            // A new hit, not one that is still rising.
            if (_hit < 0.1)
            {
                _turn = 0;
                _thump = hz;
            }

            _hit = hit;
        }
    }

    // The decay factor per step for this time constant.
    private static double Fading(double seconds) => Math.Exp(-1 / (seconds * SoundReports.VibrationRate));

    // Envelope follower with separate attack and release times.
    private sealed class Follower(double upSeconds, double downSeconds)
    {
        private readonly double _up = Fading(upSeconds), _down = Fading(downSeconds);
        private double _value;

        public double Next(double value)
        {
            var keeps = value > _value ? _up : _down;
            return _value = value + (_value - value) * keeps;
        }
    }

    // Short delay line.
    private sealed class DelayLine(double seconds)
    {
        private readonly double[] _values = new double[(int)(seconds * SoundReports.VibrationRate)];
        private int _at;

        public double Next(double value)
        {
            var old = _values[_at];
            _values[_at] = value;
            _at = (_at + 1) % _values.Length;
            return old;
        }
    }

    // Two cascaded second-order Butterworth low-pass filters.
    private sealed class DeepFilter
    {
        private readonly double _b, _a1, _a2;
        private double _x1, _x2, _y1, _y2, _z1, _z2;

        public DeepFilter(double hz)
        {
            var w = Math.Tan(Math.PI * hz / SoundReports.SampleRate);
            var n = 1 / (1 + Math.Sqrt(2) * w + w * w);
            _b = w * w * n;
            _a1 = 2 * (w * w - 1) * n;
            _a2 = (1 - Math.Sqrt(2) * w + w * w) * n;
        }

        public double Next(double x)
        {
            var y = _b * (x + 2 * _x1 + _x2) - _a1 * _y1 - _a2 * _y2;
            var z = _b * (y + 2 * _y1 + _y2) - _a1 * _z1 - _a2 * _z2;
            (_x2, _x1) = (_x1, x);
            (_y2, _y1) = (_y1, y);
            (_z2, _z1) = (_z1, z);
            return z;
        }
    }
}
