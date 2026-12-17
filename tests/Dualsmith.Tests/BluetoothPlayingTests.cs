// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Audio;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Settings;
using Xunit;

namespace Dualsmith.Tests;

/// <summary>Checks the output reports sent while audio is playing.</summary>
public sealed class BluetoothPlayingTests : IDisposable
{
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

    private readonly SilentHid _hid = new();
    private readonly DualSenseDevice _device;
    private readonly BluetoothSound _sound;

    public BluetoothPlayingTests()
    {
        var settings = new AudioSettings();
        _device = new DualSenseDevice(_hid) { OutputEnabled = true };
        _sound = new BluetoothSound(_device, new AudioLayer(() => settings));
    }

    public void Dispose()
    {
        _sound.Dispose();
        _device.Dispose();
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

}
