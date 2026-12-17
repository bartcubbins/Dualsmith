// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.Effects;

/// <summary>Current audio levels, all 0..1.</summary>
/// <param name="Level">Smoothed loudness.</param>
/// <param name="Peak">
/// Level between the average and the peak of the last seconds. Rises instantly and falls quickly, for the player LEDs.
/// </param>
/// <param name="Beat">1 at a beat, then fades out.</param>
/// <param name="Bands">Bit mask of the five bands that currently stand out, lowest band first.</param>
/// <param name="Leader">Position of the dominant band: 0 = lowest, 1 = highest, interpolated during changes.</param>
public readonly record struct MusicLevels(
    double Level,
    double Peak,
    double Beat,
    double Bass,
    double Middle,
    double Treble,
    byte Bands = 0,
    double Leader = 0);

/// <summary>
/// Detects loudness, tone and beats in 48 kHz stereo audio. Levels are relative to the loudest moment of the last
/// seconds, so quiet music works as well.
/// </summary>
public sealed class MusicAnalyzer
{
    private const double Rate = 48000, BassHz = 150, TrebleHz = 2500;
    // Time constants in seconds: smoothing, average level and peak level.
    private const double Smooth = 0.3, PeakFall = 0.15, BeatFall = 0.25, LeaderChange = 0.08;
    private const double Usual = 1, Memory = 10;
    private const double PeakRise = 0.04, PeakRange = 3;
    // The lowest LED turns on this far below the average level, relative to the range up to the peak. The range has a
    // minimum relative to the peak, otherwise a steady tone would look like music.
    private const double BelowUsual = 0.4, MinRange = 0.1;
    // Keeps at least one LED on while there is audio.
    private const double MinPeak = 0.05;
    // Limits flashing to three times per second.
    private const double ShortestBeat = 0.34;

    // Silence threshold, 1 = full scale.
    private const double Noise = 0.002;

    private readonly double _bassStep = Step(BassHz), _trebleStep = Step(TrebleHz);
    private readonly double[] _loudest = [Noise, Noise, Noise, Noise];
    // Hz.
    private readonly Band[] _bands = [new(80), new(250), new(800), new(2500), new(8000)];
    private double _low, _lower, _notHigh, _usualBass, _sinceBeat = double.MaxValue;
    private double _level, _bass, _middle, _treble;
    private double _sound, _strength, _usualStrength, _loud, _peak;
    private bool _ready = true;
    private int _leading;
    private double _leader, _sinceLeader = double.MaxValue;

    public MusicLevels Now =>
        new(_level, _peak, Math.Exp(-_sinceBeat / BeatFall), _bass, _middle, _treble, GetChannels(), _leader);

    private byte GetChannels()
    {
        byte lit = 0;
        for (var i = 0; i < _bands.Length; i++)
        {
            if (_bands[i].IsLit)
            {
                lit |= (byte)(1 << i);
            }
        }

        return lit;
    }

    // The coefficient of a one-pole low-pass filter.
    private static double Step(double frequency) => 1 - Math.Exp(-2 * Math.PI * frequency / Rate);

    public void Feed(ReadOnlySpan<short> stereo)
    {
        var count = stereo.Length / 2;
        if (count == 0) return;

        double all = 0, bass = 0, middle = 0, treble = 0;
        for (var i = 0; i < count; i++)
        {
            // Mono mix, -1..1.
            var x = (stereo[i * 2] + stereo[i * 2 + 1]) / 65536.0;

            // The bass is filtered twice. The remainder is split into mids and treble.
            _low += (x - _low) * _bassStep;
            _lower += (_low - _lower) * _bassStep;
            _notHigh += (x - _notHigh) * _trebleStep;

            foreach (var band in _bands)
            {
                band.Feed(x);
            }

            all += x * x;
            bass += _lower * _lower;
            middle += (_notHigh - _lower) * (_notHigh - _lower);
            treble += (x - _notHigh) * (x - _notHigh);
        }

        var dt = count / Rate;
        var loud = Share(0, all / count, dt);
        var low = Share(1, bass / count, dt);
        FindBeat(low, dt);

        foreach (var band in _bands)
        {
            band.Update(count, dt, _loudest[0]);
        }

        FindLeader(dt);

        var k = 1 - Math.Exp(-dt / Smooth);
        _level += (loud - _level) * k;
        _bass += (low - _bass) * k;
        _middle += (Share(2, middle / count, dt) - _middle) * k;
        _treble += (Share(3, treble / count, dt) - _treble) * k;
        _peak = InRange(all / count, dt);
    }

    // The loudness relative to a slowly decaying peak.
    private double Share(int band, double power, double dt)
    {
        var now = Math.Sqrt(power);
        _loudest[band] = Math.Max(Math.Max(now, Noise), _loudest[band] * Math.Exp(-dt / Memory));
        return now < Noise ? 0 : now / _loudest[band];
    }

    // Modern music is heavily compressed, so relative to its peak it is always loud. The range therefore starts at the
    // average level.
    private double InRange(double power, double dt)
    {
        _sound += (Math.Sqrt(power) - _sound) * (1 - Math.Exp(-dt / PeakRise));
        _strength = Math.Max(_sound, _strength * Math.Exp(-dt / PeakFall));
        var forgotten = 1 - Math.Exp(-dt / PeakRange);
        _usualStrength += (_strength - _usualStrength) * forgotten;
        _loud = Math.Max(_strength, _loud + (_strength - _loud) * forgotten);
        if (_strength < Noise) return 0;

        var range = Math.Max((_loud - _usualStrength) * (1 + BelowUsual), _loud * MinRange);
        return Math.Clamp(1 - (_loud - _strength) / range, MinPeak, 1);
    }

    // Each band is compared with its own average loudness, otherwise the bass would always win.
    private void FindLeader(double dt)
    {
        _sinceLeader += dt;
        var best = _leading;

        for (var i = 0; i < _bands.Length; i++)
        {
            if (_bands[i].Standout > _bands[best].Standout * 1.1)
            {
                best = i;
            }
        }

        if (best != _leading && _sinceLeader >= ShortestBeat)
        {
            _leading = best;
            _sinceLeader = 0;
        }

        _leader += ((double)_leading / (_bands.Length - 1) - _leader) * (1 - Math.Exp(-dt / LeaderChange));
    }

    // One equaliser band: a band-pass filter applied twice for better separation.
    private sealed class Band
    {
        // Q of the filter.
        private const double Narrow = 2;
        // Relative to the whole signal: bands without content stay dark.
        private const double Faintest = 0.08;

        // Filter coefficients, followed by the last two inputs (x) and the outputs of the first (y) and second (z)
        // stage.
        private readonly double _b, _a1, _a2;
        private double _x1, _x2, _y1, _y2, _z1, _z2;
        private double _power, _loudest, _usual, _share;

        // Each band controls a single LED. In dense music every band is always loud, so the LED shows what is louder
        // than average, with hysteresis to avoid flickering.
        private const double Min = 0.5, OverUsual = 1.4, Max = 0.93, Release = 0.88, Shortest = 0.15;

        private double _sinceChange = double.MaxValue;

        public double Level { get; private set; }

        public bool IsLit { get; private set; }

        /// <summary>
        /// How far the band is above its average, 0 if barely audible. Drum hits spill into the next band, so the share
        /// of the total level counts as well.
        /// </summary>
        public double Standout => Level < 0.2 ? 0 : Level / (_usual + 0.1) * Math.Sqrt(_share);

        /// <summary>The band-pass of the "Audio EQ Cookbook" by Robert Bristow-Johnson.</summary>
        public Band(double frequency)
        {
            var w = 2 * Math.PI * frequency / Rate;
            var alpha = Math.Sin(w) / (2 * Narrow);
            _b = alpha / (1 + alpha);
            _a1 = -2 * Math.Cos(w) / (1 + alpha);
            _a2 = (1 - alpha) / (1 + alpha);
        }

        public void Feed(double x)
        {
            var y = _b * (x - _x2) - _a1 * _y1 - _a2 * _y2;
            var z = _b * (y - _y2) - _a1 * _z1 - _a2 * _z2;
            _x2 = _x1;
            _x1 = x;
            _y2 = _y1;
            _y1 = y;
            _z2 = _z1;
            _z1 = z;
            _power += z * z;
        }

        public void Update(int count, double dt, double loudestOfAll)
        {
            var now = Math.Sqrt(_power / count);
            _power = 0;
            _loudest = Math.Max(
                Math.Max(now, Math.Max(Noise, Faintest * loudestOfAll)), _loudest * Math.Exp(-dt / Memory));
            Level = Math.Max(now / _loudest, Level * Math.Exp(-dt / PeakFall));
            _share = Math.Max(now / loudestOfAll, _share * Math.Exp(-dt / PeakFall));
            _usual += (Level - _usual) * (1 - Math.Exp(-dt / (2 * Usual)));

            _sinceChange += dt;
            var needed = Math.Clamp(_usual * OverUsual, Min, Max) * (IsLit ? Release : 1);
            if (Level > needed != IsLit && _sinceChange >= Shortest)
            {
                IsLit = !IsLit;
                _sinceChange = 0;
            }
        }
    }

    // A beat is a sudden rise of the bass. A sustained low note counts only once.
    private void FindBeat(double bass, double dt)
    {
        // Rise and calm are relative to the average bass level.
        const double min = 0.3, rise = 1.4, calm = 1.1;
        _sinceBeat += dt;
        if (_ready && _sinceBeat >= ShortestBeat && bass > min && bass > _usualBass * rise)
        {
            _sinceBeat = 0;
            _ready = false;
        }
        else if (bass < _usualBass * calm)
        {
            _ready = true;
        }

        _usualBass += (bass - _usualBass) * (1 - Math.Exp(-dt / Usual));
    }
}
