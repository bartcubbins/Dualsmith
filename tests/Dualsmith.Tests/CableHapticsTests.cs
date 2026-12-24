// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Audio;
using Dualsmith.Core.DualSense;
using Xunit;

namespace Dualsmith.Tests;

/// <summary>Checks the audio sent to a wired controller.</summary>
[Collection(BluetoothPlayingTests.SoundOfAGame)]
public sealed class CableHapticsTests : IDisposable
{
    private const int Game = 7;

    // Two beats per second on the left channel, in real time.
    private sealed class Beats : IPcSound
    {
        private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
        private int _at;

        public int Behind { get; set; }

        public bool Read(Span<short> block)
        {
            if (_clock.Elapsed.TotalSeconds * SoundReports.SampleRate < _at) return false;

            block.Clear();
            for (var i = 0; i < block.Length; i += 2, _at++)
            {
                var t = (double)_at / SoundReports.SampleRate % 0.5;
                block[i] = (short)(20000 * Math.Exp(-t / 0.05) * Math.Sin(2 * Math.PI * 60 * t));
            }

            return true;
        }

        public void Dispose() { }
    }

    // Records what was played and can be disconnected.
    private sealed class Motors : IMotorOutput
    {
        private readonly List<short> _played = [];
        private volatile bool _isGone, _isClosed;

        public bool IsGone { get => _isGone; set => _isGone = value; }
        public bool IsClosed => _isClosed;

        public bool Write(ReadOnlySpan<short> samples)
        {
            lock (_played)
            {
                _played.AddRange(samples);
            }

            return !IsGone;
        }

        public int Loudest(int channel)
        {
            lock (_played)
            {
                return _played.Where((_, i) => i % MotorSamples.Channels == channel)
                    .Select(s => Math.Abs((int)s)).DefaultIfEmpty().Max();
            }
        }

        public void Dispose() => _isClosed = true;
    }

    private readonly DualSenseDevice _device = new(new SilentHid()) { OutputEnabled = true };
    private readonly CableHaptics _haptics;
    private readonly Motors _motors = new();

    public CableHapticsTests()
    {
        TestPlatform.SoundOf = _ => new Beats();
        TestPlatform.InFront = Game;
        TestPlatform.Motors = _motors;
        _haptics = new CableHaptics(_device, Guid.NewGuid());
    }

    public void Dispose()
    {
        _haptics.Dispose();
        _device.Dispose();
        TestPlatform.SoundOf = null;
        TestPlatform.InFront = 0;
        TestPlatform.Motors = null;
    }

    [Fact]
    public async Task PlaysOnMatchingSide()
    {
        _haptics.Feel = new HapticsFeel(1, 0.4);
        await Task.Delay(400);
        _haptics.Dispose();

        Assert.True(_motors.Loudest(2) > 8000);
        // The audible channels are silent.
        Assert.Equal((0, 0, 0), (_motors.Loudest(0), _motors.Loudest(1), _motors.Loudest(3)));
        Assert.True(_motors.IsClosed);
    }

    [Fact]
    public async Task SilentWhileDisabled()
    {
        await Task.Delay(200);
        Assert.Equal(0, _motors.Loudest(2));

        _haptics.Feel = new HapticsFeel(1, 0.4);
        await Task.Delay(300);
        _haptics.Feel = null;
        await Task.Delay(200);
        Assert.True(_motors.IsClosed);
    }

    [Fact]
    public async Task ReleasesUnpluggedController()
    {
        _haptics.Feel = new HapticsFeel(1, 0.4);
        await Task.Delay(200);
        Assert.False(_motors.IsClosed);

        _motors.IsGone = true;
        await Task.Delay(200);
        Assert.True(_motors.IsClosed);
    }

    [Fact]
    public void InterpolatesLinearly()
    {
        var samples = new short[2 * 16 * MotorSamples.Channels];
        new MotorSamples().Convert([127, 0, 127, -127], samples);

        var left = samples.Where((_, i) => i % MotorSamples.Channels == 2).ToArray();
        Assert.Equal(left.Order(), left);
        Assert.All(left.Zip(left.Skip(1)), s => Assert.InRange(s.Second - s.First, 0, 2100));
        Assert.Equal((32766, -32766), (samples[^2], samples[^1]));
    }
}
