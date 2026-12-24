// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Audio;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Settings;
using Xunit;

namespace Dualsmith.Tests;

/// <summary>Checks the output reports sent while audio is playing.</summary>
[Collection(SoundOfAGame)]
public sealed class BluetoothPlayingTests : IDisposable
{
    /// <summary>The tests share the static platform, so they must not run in parallel.</summary>
    public const string SoundOfAGame = "Sound of a game";

    private const byte Motors = 0x32, OneFrame = 0x36, TwoFrames = 0x39;

    private sealed class Shake(int blocks) : IVibrationSource
    {
        private int _left = blocks;

        public bool Read(Span<sbyte> block)
        {
            block.Fill(20);
            return _left-- > 0;
        }
    }

    private const int Game = 7, Messenger = 8;

    // A game that plays two beats per second. Other programs are silent.
    private sealed class Beats(int process) : IPcSound
    {
        private int _at;

        public int Behind { get; set; }

        public bool Read(Span<short> block)
        {
            if (process != Game) return false;

            for (var i = 0; i < block.Length; i += 2, _at++)
            {
                var t = (double)_at / SoundReports.SampleRate % 0.5;
                block[i] = block[i + 1] = (short)(20000 * Math.Exp(-t / 0.05) * Math.Sin(2 * Math.PI * 60 * t));
            }

            return true;
        }

        public void Dispose() { }
    }

    // A game that sends haptics to the virtual controller.
    private sealed class Card : ISoundCard
    {
        public bool IsPlaying => true;
        public event Action? Started { add { } remove { } }
        public (int Sound, int Microphone) Gaps => default;

        public bool Read(Span<short> sound, Span<sbyte> motors, int behind)
        {
            sound.Clear();
            motors.Fill(7);
            return true;
        }
    }

    private readonly SilentHid _hid = new();
    private readonly DualSenseDevice _device;
    private readonly BluetoothSound _sound;

    public BluetoothPlayingTests()
    {
        var settings = new AudioSettings();
        _device = new DualSenseDevice(_hid) { OutputEnabled = true };
        _sound = new BluetoothSound(_device, new AudioLayer(() => settings));
        TestPlatform.SoundOf = process => new Beats(process);
        TestPlatform.InFront = Game;
    }

    public void Dispose()
    {
        _sound.Dispose();
        _device.Dispose();
        TestPlatform.SoundOf = null;
        TestPlatform.InFront = 0;
    }

    private byte[][] Sent => [.. _hid.Written.Where(r => r[0] is Motors or OneFrame or TwoFrames)];

    private static short[] Tone(int blocks) =>
    [
        .. Enumerable.Range(0, blocks * SoundReports.BlockSamples * 2).Select(i => (short)(9000 * Math.Sin(i / 20.0)))
    ];

    [Fact]
    public async Task SendsBlocksInPairs()
    {
        using (_sound.Play(new SampleSource(Tone(9)), AudioPath.Speaker))
        {
            await Task.Delay(400);
        }

        Assert.Equal([TwoFrames, TwoFrames, TwoFrames, TwoFrames, OneFrame], Sent.Select(r => r[0]));
    }

    [Fact]
    public async Task SilenceIsNotSent()
    {
        using (_sound.Play(new SampleSource(new short[9 * SoundReports.BlockSamples * 2]), AudioPath.Speaker))
        {
            await Task.Delay(300);
        }

        Assert.Empty(Sent);
    }

    [Fact]
    public async Task VibrationWithoutSoundStops()
    {
        _sound.Vibrate(new Shake(5));
        await Task.Delay(300);
        Assert.Equal(Enumerable.Repeat(Motors, 5), Sent.Select(r => r[0]));
        Assert.All(Sent, r => Assert.Equal(20, r[13]));

        // Can be restarted after its thread has ended.
        _sound.Vibrate(new Shake(2));
        await Task.Delay(300);
        Assert.Equal(7, Sent.Length);
    }

    [Fact]
    public async Task HapticsFromGameAreSilent()
    {
        _sound.Feel = new HapticsFeel(1, 0);
        await Task.Delay(500);
        _sound.Feel = null;

        Assert.NotEmpty(Sent);
        Assert.All(Sent, r => Assert.Equal(Motors, r[0]));
        Assert.Contains(Sent, r => (sbyte)r[13] is > 30 or < -30);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(Messenger)]
    public async Task HapticsUseForegroundProgram(int inFront)
    {
        TestPlatform.InFront = inFront;
        _sound.Feel = new HapticsFeel(1, 0);
        await Task.Delay(300);

        Assert.Empty(Sent);
    }

    [Fact]
    public async Task HapticsContinueInOwnWindow()
    {
        _sound.Feel = new HapticsFeel(1, 0);
        await Task.Delay(100);
        TestPlatform.InFront = null;
        // Longer than the polling interval for the active window.
        await Task.Delay(700);
        var before = Sent.Length;
        await Task.Delay(600);

        Assert.True(Sent.Length > before);
    }

    [Fact]
    public async Task NativeHapticsHavePriority()
    {
        _sound.Feel = new HapticsFeel(1, 0);
        _sound.SetSource(new Card(), () => 1);
        await Task.Delay(300);
        _sound.SetSource(null, () => 1);

        // The first block may arrive before the game.
        Assert.All(Sent[2..^20], r => Assert.Equal(7, r[13]));
    }
}
