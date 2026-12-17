// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Audio;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public class BluetoothSoundTests
{
    private const int Block = SoundReports.BlockSamples;

    private static short[] Tone(int block, double frequency)
    {
        var s = new short[Block * 2];
        for (var i = 0; i < Block; i++)
        {
            s[i * 2] =
                s[i * 2 + 1] =
                    (short)(10000 * Math.Sin(2 * Math.PI * frequency * (block * Block + i) / SoundReports.SampleRate));
        }

        return s;
    }

    [Theory]
    [InlineData(false, 0x93)]
    [InlineData(true, 0x96)]
    public void SoundReportLayout(bool headphones, byte kind)
    {
        var frame = Enumerable.Range(1, SoundReports.FrameBytes).Select(i => (byte)i).ToArray();
        var r = SoundReports.Sound(5, 7, frame, [], headphones, false);
        Assert.Equal(398, r.Length);
        Assert.Equal([0x36, 0x50, 0x91, 7, 0xFE], r[..5]);
        Assert.Equal([7, 0x92, 64], r[10..13]);
        Assert.All(r[13..77], b => Assert.Equal(0, b));
        Assert.Equal([kind, 200], r[77..79]);
        Assert.Equal(frame, r[79..279]);
        Assert.True(Crc32.Verify(Crc32.SeedOutput, r));
    }

    /// <summary>The layout of audio_send_double in DS5Dongle.</summary>
    [Theory]
    [InlineData(false, 0xD3)]
    [InlineData(true, 0xD6)]
    public void SendsTwoFramesPerReport(bool headphones, byte kind)
    {
        static sbyte[] Motors(sbyte value) => [.. Enumerable.Repeat(value, SoundReports.VibrationBytes)];

        var first = Enumerable.Range(1, SoundReports.FrameBytes).Select(i => (byte)i).ToArray();
        var second = first.Reverse().ToArray();
        var r = SoundReports.Pair(5, 9, first, second, Motors(3), Motors(4), headphones, true);
        Assert.Equal(547, r.Length);
        Assert.Equal([0x39, 0x50, 0x91, 6, 0x7F, 96, 96, 96, 96, 9, 0xD2, 64], r[..12]);
        Assert.All(r[12..76], b => Assert.Equal(3, b));
        Assert.All(r[76..140], b => Assert.Equal(4, b));
        Assert.Equal([kind, 200], r[140..142]);
        Assert.Equal(first, r[142..342]);
        Assert.Equal(second, r[342..542]);
        Assert.Equal(0, r[542]);
        Assert.True(Crc32.Verify(Crc32.SeedOutput, r));
        Assert.Equal(0x7E, SoundReports.Pair(5, 9, first, second, Motors(0), Motors(0), headphones, false)[4]);
    }

    [Fact]
    public void MotorReportLayout()
    {
        var r = SoundReports.Sound(0, 1, [], Enumerable.Range(-32, 64).Select(i => (sbyte)i).ToArray(), false, false);
        Assert.Equal((142, 0x32, 0x92, 64), (r.Length, r[0], r[11], r[12]));
        Assert.Equal(((byte)224, (byte)31, (byte)0), (r[13], r[76], r[77]));
        Assert.True(Crc32.Verify(Crc32.SeedOutput, r));
    }

    [Fact]
    public void VibrationTestAlternatesMotors()
    {
        var source = new VibrationTest();
        var all = new List<sbyte>();

        var block = new sbyte[SoundReports.VibrationBytes];
        while (source.Read(block))
        {
            all.AddRange(block);
        }

        Assert.InRange(
            all.Count / 2.0 / SoundReports.VibrationRate, VibrationTest.Seconds, VibrationTest.Seconds + 0.02);

        int Loudest(double from, double to, int side) =>
            Enumerable.Range((int)(from * 3000), (int)((to - from) * 3000)).Max(i => Math.Abs((int)all[i * 2 + side]));

        Assert.Equal((49, 0), (Loudest(0, 0.4, 0), Loudest(0, 0.4, 1)));
        Assert.Equal((0, 49), (Loudest(0.7, 1.1, 0), Loudest(0.7, 1.1, 1)));
        Assert.InRange(Loudest(1.4, 3, 0), 45, 50);
        Assert.InRange(Math.Abs((int)all[^1]), 0, 3);
    }

    [Fact]
    public void RecognizesMicrophoneReport()
    {
        var on = SoundReports.Microphone(1, true);
        Assert.Equal([0x32, 0x10, 0x91, 1, 3], on[..5]);
        Assert.Equal((142, true), (on.Length, Crc32.Verify(Crc32.SeedOutput, on)));

        var report = new byte[78];
        report[0] = 0x31;
        report[1] = 0x01;
        report[3] = 42;
        Assert.True(SoundReports.MicrophoneFrame(report).IsEmpty);
        report[1] = 0x02;
        Assert.Equal((71, 42), (SoundReports.MicrophoneFrame(report).Length, SoundReports.MicrophoneFrame(report)[0]));
    }

    /// <summary>
    /// The controller plays 480 samples in the time of 512, so the pitch must be 16/15 higher at the same volume.
    /// </summary>
    [Theory]
    [InlineData(440)]
    [InlineData(9000)]
    public void OpusRoundTrip(double frequency)
    {
        var encoder = new SoundEncoder();
        var decoder = new OpusDecoder(SoundReports.SampleRate, 2);
        var all = new List<float>();
        var output = new short[SoundReports.FrameSamples * 2];

        for (var b = 0; b < 60; b++)
        {
            Assert.Equal(SoundReports.FrameSamples, decoder.Decode(encoder.Encode(Tone(b, frequency)), output));
            if (b >= 20)
            {
                all.AddRange(output.Select(v => v / 32768f));
            }
        }

        double re = 0, im = 0, power = 0;
        var count = all.Count / 2;
        for (var i = 0; i < count; i++)
        {
            var angle = 2 * Math.PI * frequency * 16 / 15 * i / SoundReports.SampleRate;
            re += all[i * 2] * Math.Cos(angle);
            im += all[i * 2] * Math.Sin(angle);
            power += all[i * 2] * all[i * 2];
        }

        var amplitude = 2 * Math.Sqrt(re * re + im * im) / count * 32768;
        Assert.InRange(amplitude, 9000, 11000);
        // Only the tone, no noise.
        Assert.InRange(amplitude * amplitude / 2 / (power / count * 32768 * 32768), 0.97, 1.01);
    }

    [Fact]
    public void SkipsDamagedFrames()
    {
        Assert.Equal(SoundReports.FrameBytes, new SoundEncoder().Encode(Tone(0, 440)).Length);
        var decoder = new OpusDecoder(SoundReports.SampleRate, 1);
        var samples = new short[SoundReports.FrameSamples];
        Assert.Equal((0, 0), (decoder.Decode([1, 2, 3], samples), decoder.Decode([], samples)));
        // Unsupported sample rate.
        Assert.Throws<InvalidOperationException>(() => new OpusDecoder(44100, 1));
    }

    [Fact]
    public void MissingDeviceStaysInList()
    {
        (string, string)[] found = [("a", "Speakers"), ("b", "Cable")];
        Assert.Equal([null, "a", "b"], SoundViewModel.Devices(found, "none", "b").Select(d => d.Item1));
        Assert.Equal((string?)"gone", SoundViewModel.Devices(found, "none", "gone")[^1].Item1);
    }

    [Fact]
    public void PadsSamplesWithSilence()
    {
        var source = new SampleSource([1, 2, 3]);
        var block = new short[2];
        Assert.True(source.Read(block));
        Assert.True(source.Read(block));
        Assert.Equal([3, 0], block);
        Assert.False(source.Read(block));
    }

    [Theory]
    [InlineData(AudioOutput.Default, false, false)]
    [InlineData(AudioOutput.Default, true, true)]
    [InlineData(AudioOutput.Speaker, true, false)]
    [InlineData(AudioOutput.Headphones, false, true)]
    public void UsesSelectedOutput(AudioOutput output, bool plugged, bool headphones)
    {
        var layer = new AudioLayer(() => new AudioSettings { Output = output });
        Assert.Equal(headphones, layer.UsesHeadphones(plugged));
        layer.TestPath = AudioPath.Speaker;
        Assert.False(layer.UsesHeadphones(plugged));
    }

    /// <summary>The controller is hidden or shown while a game is using the microphone.</summary>
    [Fact]
    public void MicrophoneFollowsHiding()
    {
        var hid = new SilentHid { CanKeepInput = false };
        using var device = new DualSenseDevice(hid);
        // The microphone is not in use.
        device.FollowHiding();
        Assert.False(device.IsMicrophoneOn);

        device.MicrophoneReceived += _ => { };
        Assert.False(device.IsMicrophoneOn);
        hid.CanKeepInput = true;
        device.FollowHiding();
        Assert.True(device.IsMicrophoneOn);
        hid.CanKeepInput = false;
        device.FollowHiding();
        Assert.False(device.IsMicrophoneOn);
    }

    [Fact]
    public void ReportsWhyMicrophoneIsOff()
    {
        var hid = new SilentHid { CanKeepInput = false };
        using var device = new DualSenseDevice(hid);
        var problem = Assert.Throws<InvalidOperationException>(() => BluetoothMicrophone.Open(device));
        Assert.Equal("sound.MicrophoneStaysOff", problem.Message);

        hid.CanKeepInput = true;
        // The microphone test has ended.
        device.FollowHiding();
        Assert.False(device.IsMicrophoneOn);
        using var microphone = BluetoothMicrophone.Open(device);
        Assert.True(device.IsMicrophoneOn);
    }

    /// <summary>The Linux driver interprets microphone data as buttons.</summary>
    [Fact]
    public void MicrophoneRequiresExclusiveInput()
    {
        var hid = new SilentHid();
        using var device = new DualSenseDevice(hid);
        DualSenseDevice.MicrophoneHandler listener = _ => { };

        device.MicrophoneReceived += listener;
        Assert.True(device.IsMicrophoneOn);
        device.MicrophoneReceived -= listener;
        Assert.False(device.IsMicrophoneOn);
        // Grabbed before it is enabled, released after it is disabled.
        Assert.Equal([(true, 0), (false, 2)], hid.Kept);

        hid.CanKeepInput = false;
        device.MicrophoneReceived += listener;
        Assert.False(device.IsMicrophoneOn);
        Assert.Equal(2, hid.Written.Count);
        device.MicrophoneReceived -= listener;
    }
}
