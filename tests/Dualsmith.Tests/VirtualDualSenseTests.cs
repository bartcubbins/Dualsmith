// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Dualsmith.Core;
using Dualsmith.Core.Audio;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;
using Xunit;

namespace Dualsmith.Tests;

/// <summary>Not run in parallel, because the timing of these tests is sensitive to CPU load.</summary>
[CollectionDefinition(nameof(InTime), DisableParallelization = true)]
public class InTime;

[Collection(nameof(InTime))]
public class VirtualDualSenseTests
{
    private static byte[]? RealFeature(byte id)
    {
        if (id is not (0x05 or 0x09 or 0x20)) return null;

        var r = new byte[64];
        r[0] = id;

        for (var i = 1; i < r.Length; i++)
        {
            r[i] = (byte)i;
        }

        if (id == 0x09)
        {
            r[6] = 0xAC;
        }

        return r;
    }

    private static VirtualDualSense Device() => new(VirtualDualSense.ReadFeatures(RealFeature));

    [Fact]
    public void HasDualSenseDescriptors()
    {
        using var server = new UsbIpServer(Device());
        using var driver = new FakeUsbDriver(server.Port);
        var d = driver.Import();
        Assert.Equal("1-1", Encoding.ASCII.GetString(d, 256, 32).TrimEnd('\0'));
        Assert.Equal([0x05, 0x4C, 0x0C, 0xE6], d[300..304]);
        Assert.Equal([1, 1, 4], d[309..312]);

        Assert.Equal(18, driver.Get(0x80, 6, 0x0100, 64).Data.Length);
        // Windows reads the header first.
        Assert.Equal(9, driver.Get(0x80, 6, 0x0200, 9).Data.Length);
        var all = driver.Get(0x80, 6, 0x0200, 255).Data;
        Assert.Equal(all.Length, all[2] | all[3] << 8);
        // The published SHA-256 of the descriptor of a real DualSense.
        Assert.Equal(
            "A4C5E13FF088B3642DD2CE735EAC5207A84F2B343BB9A41095F1D6FD806DCCBF",
            Convert.ToHexString(SHA256.HashData(all)));

        var report = driver.Get(0x81, 6, 0x2200, VirtualDualSense.ReportDescriptor.Length + 64).Data;
        Assert.Equal(VirtualDualSense.ReportDescriptor, report);
        // Address of the virtual controller.
        Assert.Equal("AE0504030201", Encoding.Unicode.GetString(driver.Get(0x80, 6, 0x0303, 255).Data.AsSpan(2)));
        Assert.Equal(
            "DualSense Wireless Controller",
            Encoding.Unicode.GetString(driver.Get(0x80, 6, 0x0302, 255).Data.AsSpan(2)));
        // Rejected, but still running.
        Assert.Equal((-32, 0), (driver.Get(0x80, 6, 0x0600, 10).Status, driver.Get(0x80, 6, 0x03EE, 18).Data.Length));
    }

    [Fact]
    public void NoSoundCardWithCable()
    {
        using var server = new UsbIpServer(new VirtualDualSense(
            VirtualDualSense.ReadFeatures(RealFeature), sound: false));
        using var driver = new FakeUsbDriver(server.Port);
        Assert.Equal(1, driver.Import()[311]);
        Assert.Equal(0, driver.Get(0x80, 6, 0x0100, 18).Data[16]);
        var all = driver.Get(0x80, 6, 0x0200, 255).Data;

        Assert.Equal((41, 41, 1), (all.Length, all[2] | all[3] << 8, all[4]));
        Assert.Equal(VirtualDualSense.ReportDescriptor.Length, all[25] | all[26] << 8);
        Assert.Equal(-32, driver.Set(0x01, 11, 1, 1));
        Assert.Equal(-32, driver.Get(0xA1, 0x81, 0x0200, 2, 0x0200).Status);
    }

    [Fact]
    public void VolumeAndStreamControls()
    {
        var device = Device();
        using var server = new UsbIpServer(device);
        using var driver = new FakeUsbDriver(server.Port);
        driver.Import();

        int Volume(byte request, int unit) =>
            BinaryPrimitives.ReadInt16LittleEndian(driver.Get(0xA1, request, 0x0200, 2, unit << 8).Data);

        Assert.Equal((-25600, 0, 256), (Volume(0x82, 2), Volume(0x83, 2), Volume(0x84, 2)));
        Assert.Equal((0, 12288), (Volume(0x82, 5), Volume(0x83, 5)));
        Assert.Equal(0, driver.Set(0x21, 1, 0x0200, 0x0200, [0x00, 0xF6]));
        Assert.Equal((-2560, 12288), (Volume(0x81, 2), Volume(0x81, 5)));
        Assert.Equal(0, driver.Set(0x21, 1, 0x0100, 0x0500, [1]));
        Assert.Equal([1], driver.Get(0xA1, 0x81, 0x0100, 1, 0x0500).Data);
        Assert.Equal(-32, driver.Get(0xA1, 0x81, 0x0200, 2, 0x0700).Status);

        for (var i = 1; i <= 2; i++)
        {
            Assert.Equal([0], driver.Get(0x81, 10, 0, 1, i).Data);
            Assert.Equal(0, driver.Set(0x01, 11, 1, i));
            Assert.Equal([1], driver.Get(0x81, 10, 0, 1, i).Data);
        }

        Assert.Equal((true, true), (device.Sound!.IsPlaying, device.Sound.IsRecording));
        Assert.Equal((-32, -32), (driver.Set(0x01, 11, 1, 3), driver.Set(0x01, 11, 2, 1)));
        driver.Set(0x01, 11, 0, 1);
        Assert.False(device.Sound.IsPlaying);
    }

    [Fact]
    public void CompletesSoundOnTime()
    {
        var device = Device();
        using var server = new UsbIpServer(device);
        using var driver = new FakeUsbDriver(server.Port);
        driver.Import();
        driver.Set(0x01, 11, 1, 1);
        driver.Set(0x01, 11, 1, 2);

        static long Now() => (long)AppPlatform.Current.UsbMilliseconds;

        // The timing restarts when the queue is empty, and a slow computer may pause this test for longer than a
        // transfer takes. So send all of them while a long one is still playing.
        const int rounds = 40, lead = 500;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var started = Now();
        var number = driver.SubmitSound(false, 1, lead, 384, new byte[lead * 384]);
        var sent = Enumerable.Range(0, rounds)
            .Select(_ => driver.SubmitSound(false, 1, 10, 384, new byte[3840]))
            .ToArray();

        var first = driver.SoundReply(false);
        Assert.Equal((number, 0, lead), (first.Number, first.Errors, first.Packets.Length));
        Assert.InRange(first.StartFrame, started - 60, started + lead);

        for (var i = 0; i < rounds; i++)
        {
            var r = driver.SoundReply(false);
            var start = first.StartFrame + lead + i * 10;
            Assert.Equal((sent[i], 0, 10), (r.Number, r.Errors, r.Packets.Length));
            // No gaps.
            Assert.InRange(r.StartFrame, start - 1, start + 1);
            // Never in the future.
            Assert.InRange(Now() - r.StartFrame, 10, int.MaxValue);
            Assert.All(r.Packets, p => Assert.Equal((384, 0), (p.Actual, p.Status)));
        }

        Assert.InRange(clock.ElapsedMilliseconds, lead + rounds * 10 - 5, lead + rounds * 10 + 1000);

        // Closing cancels the pending transfers, which are not answered again.
        var cancel = driver.Unlink(driver.SubmitSound(false, 1, 1000, 384, new byte[384000]));
        var reply = driver.Reply(false);
        Assert.Equal((4, cancel, -104), (reply.Command, reply.Number, reply.Status));
        var microphone = driver.SubmitSound(true, 2, 10, 196);
        var m = driver.SoundReply(true);

        Assert.Equal((microphone, 0, 1920), (m.Number, m.Errors, m.Data.Length));
        Assert.Equal(Enumerable.Range(0, 10).Select(i => (i * 196, 192, 0)), m.Packets);

        driver.Set(0x01, 11, 0, 1);
        driver.SubmitSound(false, 1, 10, 384, new byte[3840]);
        // Closed.
        Assert.Equal(10, driver.SoundReply(false).Errors);
        Assert.Equal(0, driver.Get(0x80, 0, 0, 2).Status);
    }

    // Channels 1 and 2 contain the audio, 3 and 4 the haptics.
    private static byte[] Card(int from, int count, Func<double, double> left, Func<double, double> right)
    {
        var s = new short[count * 4];
        for (var i = 0; i < count; i++)
        {
            var t = (from + i) / 48000.0;
            (s[i * 4], s[i * 4 + 1], s[i * 4 + 2], s[i * 4 + 3]) =
                ((short)(from + i), (short)-(from + i), (short)(left(t) * 25600), (short)(right(t) * 25600));
        }

        return MemoryMarshal.AsBytes(s.AsSpan()).ToArray();
    }

    private static double Loudest(IEnumerable<sbyte> samples) => samples.Max(s => Math.Abs((int)s));

    [Fact]
    public void SplitsSoundAndHaptics()
    {
        var card = new VirtualSoundCard();
        card.SetPlaying(true);
        var ears = new short[1024];
        var motors = new sbyte[64];
        card.Write(Card(0, 480, _ => 0, _ => 0));
        // Buffers a little first.
        Assert.False(card.Read(ears, motors));
        Assert.Equal((0, 0), card.Gaps);

        var allEars = new List<short>();
        var allMotors = new List<sbyte>();

        for (var i = 1; i < 40; i++)
        {
            // 100 Hz must pass, 5 kHz would alias to 1 kHz.
            card.Write(Card(i * 480, 480, t => Math.Sin(2 * Math.PI * 100 * t), t => Math.Sin(2 * Math.PI * 5000 * t)));
            while (card.Read(ears, motors))
            {
                allEars.AddRange(ears);
                allMotors.AddRange(motors);
            }
        }

        for (var i = 0; i < allEars.Count / 2; i++)
        {
            Assert.Equal(((short)i, (short)-i), (allEars[i * 2], allEars[i * 2 + 1]));
        }

        var settled = allMotors.Skip(256).ToList();
        Assert.InRange(Loudest(settled.Where((_, i) => i % 2 == 0)), 98, 101);
        Assert.InRange(Loudest(settled.Where((_, i) => i % 2 == 1)), 0, 1);

        // The Windows volume only affects the audible channels.
        card.Request(0x01, 2, 1, [1]);
        for (var i = 0; i < 6; i++)
        {
            card.Write(Card(1000, 512, _ => 1, _ => 1));
        }

        while (card.Read(ears, motors)) { }
        Assert.All(ears, s => Assert.Equal(0, s));
        Assert.All(motors, m => Assert.Equal(100, m));

        var gaps = card.Gaps.Sound;
        Assert.True(gaps > 0);
        card.SetPlaying(false);
        card.SetPlaying(true);
        // No old data left.
        Assert.False(card.Read(ears, motors));

        for (var i = 0; i < 6; i++)
        {
            card.Write(Card(0, 512, _ => 0, _ => 0));
        }

        Assert.True(card.Read(ears, motors));
        // A restart does not count as a gap.
        Assert.Equal(gaps, card.Gaps.Sound);
    }

    [Fact]
    public void RecoversAfterRadioDelay()
    {
        var card = new VirtualSoundCard();
        card.SetPlaying(true);
        var ears = new short[1024];
        var motors = new sbyte[64];

        for (var i = 0; i < 6; i++)
        {
            card.Write(Card(i * 512, 512, _ => 0, _ => 0));
        }

        Assert.True(card.Read(ears, motors));
        for (var i = 6; i < 14; i++)
        {
            // Nobody reads for 85 ms.
            card.Write(Card(i * 512, 512, _ => 0, _ => 0));
        }

        for (var i = 1; i < 9; i++)
        {
            Assert.True(card.Read(ears, motors, 8 - i));
            // No data was skipped.
            Assert.Equal(i * 512, ears[0]);
        }

        card.Write(Card(14 * 512, 512, _ => 0, _ => 0));
        Assert.True(card.Read(ears, motors));
        Assert.Equal(0, card.Gaps.Sound);
    }

    [Fact]
    public void ForwardsMicrophone()
    {
        var card = new VirtualSoundCard();
        var packet = new byte[196];
        card.SetRecording(true);
        Assert.Equal(192, card.ReadMicrophone(packet));
        Assert.All(packet, b => Assert.Equal(0, b));

        var opus = new OpusEncoder(48000, 1, OpusUse.Audio, SoundReports.MicrophoneFrameBytes, complexity: 9);
        var heard = new List<short>();

        for (var f = 0; f < 30; f++)
        {
            var pcm = Enumerable.Range(0, 480)
                .Select(i => (float)(8000 / 32768.0 * Math.Sin(2 * Math.PI * 500 * (f * 480 + i) / 48000.0)))
                .ToArray();
            card.AddMicrophone(opus.Encode(pcm));

            for (var i = 0; i < 10; i++)
            {
                card.ReadMicrophone(packet);
                heard.AddRange(MemoryMarshal.Cast<byte, short>(packet.AsSpan(0, 192)));
            }
        }

        var settled = heard.Skip(heard.Count / 2).ToList();
        Assert.InRange(settled.Max(s => (int)s), 6500, 9500);

        for (var i = 0; i < settled.Count; i += 2)
        {
            Assert.Equal(settled[i], settled[i + 1]);
        }

        // 500 Hz in 150 ms.
        Assert.InRange(
            settled
                .Where((_, i) => i % 2 == 0)
                .Zip(settled.Where((_, i) => i % 2 == 0).Skip(1))
                .Count(p => p.First < 0 && p.Second >= 0),
            70,
            80);

        // Corrupted.
        card.AddMicrophone([1, 2, 3]);
        card.Request(0x01, 5, 1, [1]);
        card.ReadMicrophone(packet);
        Assert.All(packet, b => Assert.Equal(0, b));
    }

    [Fact]
    public void MixingSaturates()
    {
        short[] to = [100, 30000, -30000];
        BlockPlayer.Mix([5, 10000, -10000], to);
        Assert.Equal([105, short.MaxValue, short.MinValue], to);
        sbyte[] motors = [10, 100, -100];
        BlockPlayer.Scale(motors, 2);
        Assert.Equal([20, 127, -128], motors);
        BlockPlayer.Scale(motors, 0);
        Assert.Equal([0, 0, 0], motors);
    }

    [Fact]
    public void ReportDescriptorLengths()
    {
        var d = VirtualDualSense.ReportDescriptor;
        Assert.Equal(289, d.Length);
        var bits = new Dictionary<(int Kind, int Id), int>();
        int id = 0, size = 0, count = 0;

        for (var i = 0; i < d.Length;)
        {
            var n = (d[i] & 3) == 3 ? 4 : d[i] & 3;
            var value = n == 0 ? 0
                : n == 1 ? d[i + 1]
                : d[i + 1] | d[i + 2] << 8;

            switch (d[i] & 0xFC)
            {
                case 0x84: id = value; break;
                case 0x74: size = value; break;
                case 0x94: count = value; break;
                case 0x80 or 0x90 or 0xB0:
                    bits[(d[i] & 0xFC, id)] = bits.GetValueOrDefault((d[i] & 0xFC, id)) + size * count;
                    break;
            }

            i += 1 + n;
        }

        Assert.Equal((63 * 8, 47 * 8), (bits[(0x80, 1)], bits[(0x90, 2)]));
        Assert.Equal(
            (40 * 8, 19 * 8, 63 * 8, 63 * 8),
            (bits[(0xB0, 0x05)], bits[(0xB0, 0x09)], bits[(0xB0, 0x20)], bits[(0xB0, 0x22)]));
    }

    [Fact]
    public void FeatureReportsAreReadOnly()
    {
        using var server = new UsbIpServer(Device());
        using var driver = new FakeUsbDriver(server.Port);
        driver.Import();
        Assert.Equal(RealFeature(0x05)![..41], driver.Get(0xA1, 1, 0x0305, 41).Data);

        var address = driver.Get(0xA1, 1, 0x0309, 64).Data;
        Assert.Equal(20, address.Length);
        // So that the app does not treat it as a second controller.
        Assert.True(PairingInfo.Parse(address)!.IsVirtual);
        Assert.False(PairingInfo.Parse(RealFeature(0x09))!.IsVirtual);

        // No response from the real controller.
        Assert.Equal(-32, driver.Get(0xA1, 1, 0x0322, 64).Status);
        driver.Submit(false, 0, 64, [0x21, 9, 0x80, 3, 0, 0, 64, 0], new byte[64]);
        Assert.Equal(0, driver.Reply(false).Status);
        Assert.Equal(-32, driver.Get(0xA1, 1, 0x0381, 64).Status);
    }

    [Fact]
    public void SendsNewestInput()
    {
        using var server = new UsbIpServer(Device());
        using var driver = new FakeUsbDriver(server.Port);
        var taken = new System.Collections.Concurrent.ConcurrentQueue<long>();
        server.Taken += taken.Enqueue;
        driver.Import();
        // The server is running now.
        driver.Get(0x80, 8, 0, 1);

        var first = driver.Submit(true, 4, 64);
        var second = driver.Submit(true, 4, 64);
        driver.Get(0x80, 8, 0, 1);
        server.Send([1, 10], 100);
        var reply = driver.Reply(true);

        Assert.Equal((first, 0), (reply.Number, reply.Status));
        Assert.Equal([1, 10], reply.Data);

        var cancel = driver.Unlink(second);
        reply = driver.Reply(false);
        Assert.Equal((4, cancel, -104), (reply.Command, reply.Number, reply.Status));

        server.Send([1, 11], 110);
        server.Send([1, 12], 120);
        // The others have not been requested yet.
        Assert.Equal([100], taken);
        driver.Submit(true, 4, 64);
        Assert.Equal([1, 12], driver.Reply(true).Data);
        // So the server has finished processing it.
        driver.Get(0x80, 8, 0, 1);
        Assert.Equal([100, 120], taken);
    }

    [Fact]
    public void ReceivesOutputReports()
    {
        var device = Device();
        var got = new System.Collections.Concurrent.BlockingCollection<byte[]>();
        device.OutputReceived += got.Add;
        using var server = new UsbIpServer(device);
        using var driver = new FakeUsbDriver(server.Port);

        driver.Import();
        driver.Submit(false, 3, 48, data: [2, .. new byte[47]]);
        var reply = driver.Reply(false);
        Assert.Equal((3, 0), (reply.Command, reply.Status));
        Assert.True(got.TryTake(out var report, 3000));
        Assert.Equal((2, 48), (report[0], report.Length));
        driver.Submit(false, 1, 4, data: new byte[4]);
        Assert.Equal(-32, driver.Reply(false).Status);
    }

    [Fact]
    public void AcceptsOneClient()
    {
        using var server = new UsbIpServer(Device());
        using (var driver = new FakeUsbDriver(server.Port))
        {
            driver.Import();
            Assert.ThrowsAny<SocketException>(() => new FakeUsbDriver(server.Port));
        }

        for (var i = 0; i < 100 && !server.IsClosed; i++)
        {
            Thread.Sleep(20);
        }

        Assert.Throws<IOException>(() => server.Send([1], 0));

        using var other = new UsbIpServer(Device());
        using var stranger = new FakeUsbDriver(other.Port);
        Assert.Equal(4, stranger.Import("2-2")[7]);
    }

    [Fact]
    public void InputKeepsUnmappedData()
    {
        var raw = new byte[78];
        new Random(1).NextBytes(raw);
        raw[0] = 0x31;
        raw[6] = 0;
        raw[7] = 0;
        raw[9] = 0x28;   // cross
        raw[10] &= 0xF3; // L2 and R2 follow the analogue values above
        raw[11] = 0x05;  // PS and mute

        var s = InputParser.Parse(raw, true)!;
        var p = new DeviceProfile();
        p.Emulation.Target = EmulationTarget.DualSense;
        p.Emulation.ApplyStickProcessing = p.Emulation.ApplyTriggerProcessing = false;
        var usb = VirtualDualSense.InputReport(raw.AsSpan(2), new InputMapper().Map(s, p, null), 7);

        var expected = new byte[64];
        raw.AsSpan(2, 63).CopyTo(expected.AsSpan(1));
        expected[0] = 1;
        expected[7] = 7;
        Assert.Equal(expected, usb);

        p.Emulation.TouchpadToGame = false;
        p.Emulation.Mappings.First(m => m.Source == SourceButton.Cross).Target = VirtualButton.B;
        usb = VirtualDualSense.InputReport(raw.AsSpan(2), new InputMapper().Map(s, p, null), 8);
        var seen = InputParser.Parse(usb, false)!;
        Assert.Equal(
            (true, false, false, false),
            (seen.IsPressed(Buttons.Circle), seen.IsPressed(Buttons.Cross), seen.Touch0.Active, seen.Touch1.Active));
        Assert.Equal((s.GyroX, s.SensorTimestamp), (seen.GyroX, seen.SensorTimestamp));
    }

    [Fact]
    public void KeepsAllAxisValues()
    {
        for (var i = 0; i < 256; i++)
        {
            var (x, y) = Core.Calibration.StickProcessor.Normalize((byte)i, (byte)i);
            Assert.Equal((i, i, i), (Ds4Report.Axis(x), Ds4Report.Axis(y), Ds4Report.Trigger(i / 255.0)));
        }
    }

    [Fact]
    public void AppliesOnlyFlaggedOutput()
    {
        var o = new OutputState
        {
            LightR = 9,
            PlayerLeds = 4,
            LeftTrigger = new TriggerEffect { Type = TriggerEffectType.Weapon }
        };
        var trigger = new TriggerEffect { Type = TriggerEffectType.Feedback };
        var report = OutputReportBuilder.Build(new OutputState { RightTrigger = trigger }, false, 0, true, false);
        // Only the right trigger.
        report[1] = 0x04;
        report[2] = report[39] = 0;

        var game = new GameOutput().Merge(report);
        game.Apply(o, new EmulationSettings());
        var sent = new byte[11];
        var wanted = new byte[11];
        o.RightTrigger.Write(sent);
        trigger.Write(wanted);
        Assert.Equal(wanted, sent);
        Assert.Equal((9, 4, TriggerEffectType.Weapon), (o.LightR, o.PlayerLeds, o.LeftTrigger.Type));

        report = OutputReportBuilder.Build(
            new OutputState
            {
                RumbleLeft = 200,
                RumbleRight = 100,
                LightR = 1,
                LightG = 2,
                LightB = 3,
                PlayerLeds = 21
            },
            false,
            0,
            true,
            false);
        game = game.Merge(report);
        Assert.Equal((200, 100), game.Rumble);
        game.Apply(o, new EmulationSettings());
        Assert.Equal((1, 2, 3, 21), (o.LightR, o.LightG, o.LightB, o.PlayerLeds));

        o = new OutputState { LightR = 9 };
        game.Apply(o, new EmulationSettings { UseGameLightbar = false });
        Assert.Equal(9, o.LightR);
        // Does not contain rumble data.
        Assert.Equal(
            (200, 100), game.Merge(OutputReportBuilder.Build(new OutputState(), false, 0, false, false)).Rumble);

        var stop = new byte[48];
        stop[0] = 2;
        stop[1] = 0x02;
        Assert.Equal((0, 0), game.Merge(stop).Rumble);
        Assert.Same(game, game.Merge([2, 1, 0]));
    }
}
