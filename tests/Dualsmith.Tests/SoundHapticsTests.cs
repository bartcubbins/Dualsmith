// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Audio;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;
using Xunit;

namespace Dualsmith.Tests;

/// <summary>Haptics generated from audio, and trigger effects generated from rumble.</summary>
public class SoundHapticsTests
{
    private const int Rate = SoundReports.SampleRate;
    private readonly Random _random = new(1);
    private double _boom;

    private double Noise() => _random.NextDouble() * 2 - 1;

    // A gunshot: a sudden attack with a fast decay, mostly below 1 kHz.
    private double Shot(double sinceIt)
    {
        _boom += (Noise() - _boom) * 0.12;
        return sinceIt < 0 ? 0 : 2.1 * Math.Exp(-sinceIt / 0.03) * _boom;
    }

    private static double Tone(double t, double hz, double sinceIt, double fades) =>
        sinceIt < 0 ? 0 : Math.Exp(-sinceIt / fades) * Math.Sin(2 * Math.PI * hz * t);

    private static double Click(double t, double sinceIt) => 0.6 * Tone(t, 2500, sinceIt, 0.01);
    private static double Footstep(double t, double sinceIt) => 0.2 * Tone(t, 80, sinceIt, 0.03);

    // The strength of the motors in steps of a tenth of a second.
    private static (double Left, double Right)[] Feel(
        double seconds, Func<double, double> left, Func<double, double>? right = null, double sensitivity = 0.4)
    {
        var haptics = new SoundHaptics();
        var block = new short[SoundReports.BlockSamples * 2];
        var motors = new sbyte[SoundReports.VibrationBytes];
        var felt = new List<(sbyte Left, sbyte Right)>();

        for (var at = 0; at < seconds * Rate; at += SoundReports.BlockSamples)
        {
            for (var i = 0; i < SoundReports.BlockSamples; i++)
            {
                var t = (double)(at + i) / Rate;
                var sample = left(t);
                block[i * 2] = (short)(sample * 32000);
                block[i * 2 + 1] = (short)((right == null ? sample : right(t)) * 32000);
            }

            haptics.Convert(block, new HapticsFeel(1, sensitivity), motors);
            for (var i = 0; i < motors.Length; i += 2)
            {
                felt.Add((motors[i], motors[i + 1]));
            }
        }

        return
        [
            .. felt.Chunk(SoundReports.VibrationRate / 10)
                .Select(c => (c.Average(m => Math.Abs((double)m.Left)), c.Average(m => Math.Abs((double)m.Right))))
        ];
    }

    [Fact]
    public void IgnoresSilenceAndNoise()
    {
        Assert.All(Feel(1, _ => 0), f => Assert.Equal((0, 0), f));
        Assert.All(Feel(1, _ => 0.004 * Noise()), f => Assert.Equal((0, 0), f));
    }

    [Fact]
    public void SteadyToneFades()
    {
        var hum = Feel(3, t => 0.4 * Math.Sin(2 * Math.PI * 60 * t));
        Assert.True(hum[0].Left > 20);
        Assert.All(hum[10..], f => Assert.True(f.Left < 2));
    }

    [Fact]
    public void IgnoresClick() =>
        Assert.All(Feel(2, t => Click(t, t % 0.4)), f => Assert.True(f.Left < 1));

    [Fact]
    public void FootstepsNeedHighSensitivity()
    {
        Assert.All(Feel(2, t => Footstep(t, t % 0.5)), f => Assert.True(f.Left < 1));
        Assert.Contains(Feel(2, t => Footstep(t, t % 0.5), sensitivity: 1), f => f.Left > 10);
    }

    [Fact]
    public void ShotMasksQuietSounds()
    {
        var felt = Feel(20, t => Shot(t - 0.1) + Footstep(t, t < 1 ? -1 : t % 0.5), sensitivity: 0.6);
        Assert.True(felt[1].Left > 15);
        Assert.All(felt[10..], f => Assert.True(f.Left < 1));
    }

    [Fact]
    public void DetectsEveryShotOfBurst()
    {
        var burst = Feel(2, t => Shot(t % 0.1));
        Assert.All(burst[1..^1], f => Assert.True(f.Left > 8));
    }

    [Fact]
    public void KeepsStereoSide()
    {
        var shot = Feel(1, t => Shot(t - 0.5), _ => 0);
        Assert.True(shot[5].Left > 15);
        Assert.All(shot, f => Assert.Equal(0, f.Right));
    }

    [Theory]
    [InlineData(TriggerAnswer.Resistance)]
    [InlineData(TriggerAnswer.Vibration)]
    public void TriggerFeedbackNeedsVibration(TriggerAnswer answer)
    {
        var usual = new TriggerEffect { Type = TriggerEffectType.Weapon };
        Assert.Same(usual, EmulationSession.AddFeedback(usual, answer, 0, 0));
        Assert.Same(usual, EmulationSession.AddFeedback(usual, answer, 5, 10));
        Assert.NotSame(usual, EmulationSession.AddFeedback(usual, answer, 0, 40));
        Assert.Equal(TriggerEffectType.Weapon, usual.Type);
    }

    [Fact]
    public void TriggerFeedbackScalesWithVibration()
    {
        var usual = new TriggerEffect();
        var strong = EmulationSession.AddFeedback(usual, TriggerAnswer.Vibration, 255, 40);
        var weak = EmulationSession.AddFeedback(usual, TriggerAnswer.Vibration, 0, 40);
        Assert.Equal((TriggerEffectType.Vibration, 8), (strong.Type, strong.Amplitude));
        Assert.Equal((TriggerEffectType.Vibration, 2), (weak.Type, weak.Amplitude));
        Assert.True(strong.Frequency < weak.Frequency);

        strong = EmulationSession.AddFeedback(usual, TriggerAnswer.Resistance, 255, 40);
        weak = EmulationSession.AddFeedback(usual, TriggerAnswer.Resistance, 0, 40);
        Assert.Equal((TriggerEffectType.Feedback, 8), (strong.Type, strong.Strength));
        Assert.Equal((TriggerEffectType.Feedback, 3), (weak.Type, weak.Strength));
    }
}
