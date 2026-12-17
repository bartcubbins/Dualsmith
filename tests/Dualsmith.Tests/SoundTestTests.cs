// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Audio;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public class SoundTestTests
{
    private sealed class FakeMicrophone : IMicrophone
    {
        public bool HasData { get; set; }
        public bool Failed { get; set; }
        public short[] Samples { get; set; } = [];
        public void Latest(Span<short> target) => Tone(target, 1000);
        public bool Closed { get; private set; }
        public void Dispose() => Closed = true;
    }

    private static Task<IDisposable?> NoMelody(TestTone tone) => Task.FromResult<IDisposable?>(null);

    private sealed class FakeMelody : IDisposable
    {
        public bool Stopped { get; private set; }
        public void Dispose() => Stopped = true;
    }

    [Fact]
    public async Task MelodyReplacesTone()
    {
        var sent = new List<byte[]>();
        var melody = new FakeMelody();
        var vm = new SoundTestViewModel(c => { sent.Add(c); return true; }, _ => Task.FromResult<IDisposable?>(melody),
            () => Task.FromResult<IMicrophone?>(null), _ => Task.CompletedTask);
        vm.ToggleSpeaker.Execute(null);
        await vm.Sent;
        Assert.False(melody.Stopped);
        Assert.DoesNotContain(sent, c => c[1] == 2 && c[2] == 1);
        vm.Dispose();
        await vm.Sent;
        Assert.True(melody.Stopped);
    }

    [Fact]
    public void MelodyIsQuietAndEndsInSilence()
    {
        var s = Melody.Samples();
        Assert.InRange(s.Max(v => Math.Abs((int)v)), 12000, 14000);
        Assert.InRange(s.Length / 2.0 / Melody.SampleRate, 9, 10);
        Assert.All(s[^200..], v => Assert.InRange((int)v, -1000, 1000));
        Assert.Equal(0, s[0]);
    }

    [Fact]
    public void PlaysOnSelectedOutput()
    {
        var a = new AudioLayer(() => new AudioSettings()) { TestPath = AudioPath.Speaker };
        var o = new OutputState();
        a.Apply(null!, o, 0);
        Assert.Equal((AudioPath.Speaker, 0.5), (o.AudioPath, o.SpeakerVolume));
        a.TestPath = null;
        o = new OutputState();
        a.Apply(null!, o, 0);
        Assert.Equal((AudioPath.Headphones, null), (o.AudioPath, o.SpeakerVolume));
    }

    private static void Tone(Span<short> target, double frequency)
    {
        for (var i = 0; i < target.Length; i++)
        {
            target[i] = (short)(20000 * Math.Sin(2 * Math.PI * frequency * i / SoundRecording.SampleRate));
        }
    }

    [Theory]
    [InlineData(150)]
    [InlineData(1000)]
    [InlineData(9000)]
    public void ToneRaisesMatchingBand(double frequency)
    {
        var s = new Spectrum();
        Tone(s.Samples, frequency);
        s.Update(SoundRecording.SampleRate);
        var band = Spectrum.GetBand(frequency);
        Assert.Equal(1.0, s.Bands[band]);
        Assert.All(Enumerable.Range(0, Spectrum.BandCount).Where(i => Math.Abs(i - band) > 3), i =>
            Assert.True(s.Bands[i] < 0.3, $"band {i}: {s.Bands[i]}"));
        s.Samples.Clear();
        s.Update(SoundRecording.SampleRate);
        Assert.All(s.Bands, b => Assert.Equal(0, b));
    }

    [Fact]
    public async Task ToneStopsOnClose()
    {
        var sent = new List<byte[]>();
        var vm = new SoundTestViewModel(c =>
        {
            sent.Add(c);
            return true;
        }, NoMelody, () => Task.FromResult<IMicrophone?>(null), _ => Task.CompletedTask);
        vm.ToggleSpeaker.Execute(null);
        Assert.Equal(
            (TestTone.Speaker, "sound.Stop", "sound.ToneInTheHeadphones"),
            (vm.Tone, vm.SpeakerText, vm.HeadphonesText));
        await vm.Sent;
        Assert.Equal([6, 2, 1, 1, 0], sent[^1]);
        vm.Dispose();
        await vm.Sent;
        Assert.Equal([6, 2, 0, 1, 0], sent[^1]);
    }

    [Fact]
    public async Task RecordsAndPlaysMicrophone()
    {
        var mic = new FakeMicrophone { Samples = [1, 2, 3] };
        short[] played = [];
        var vm = new SoundTestViewModel(_ => true, NoMelody, () => Task.FromResult<IMicrophone?>(mic), s =>
        {
            played = s;
            return Task.CompletedTask;
        });
        Assert.False(vm.PlayRecording.CanExecute(null));
        await vm.ToggleMicrophone.ExecuteAsync();
        Assert.True(vm.IsListening);
        mic.HasData = true;
        vm.Tick();
        Assert.Equal(("sound.SpeakNow", 1.0), (vm.Status, vm.Bands()[Spectrum.GetBand(1000)]));
        await vm.ToggleMicrophone.ExecuteAsync();
        Assert.Equal(0, vm.Bands()[Spectrum.GetBand(1000)]);
        Assert.True(vm.PlayRecording.CanExecute(null));
        await vm.PlayRecording.ExecuteAsync();
        Assert.Equal([1, 2, 3], played);
    }

    [Fact]
    public async Task MissingMicrophoneIsExplained()
    {
        var vm = new SoundTestViewModel(
            _ => true, NoMelody, () => Task.FromResult<IMicrophone?>(null), _ => Task.CompletedTask);
        await vm.ToggleMicrophone.ExecuteAsync();
        Assert.Equal((false, "sound.WindowsDoesNotSeeTheMicrophone"), (vm.IsListening, vm.Status));
    }

    [Fact]
    public void WavHeader()
    {
        var wav = SoundRecording.Wav([1, -1]);
        Assert.Equal((48, 40, 4), (wav.Length, BitConverter.ToInt32(wav, 4), BitConverter.ToInt32(wav, 40)));
    }
}

public class PairedLedsTests
{
    private static bool IsSymmetric(int leds) => LightEffects.Mirror((byte)leds) == leds;

    [Theory]
    [InlineData(5, 0b00100)]
    [InlineData(25, 0b01010)]
    [InlineData(45, 0b01110)]
    [InlineData(65, 0b11011)]
    [InlineData(100, 0b11111)]
    public void LevelIsCentered(int percent, byte leds) =>
        Assert.Equal(leds, LightEffects.LevelLeds(percent, true));

    /// <summary>LEDs 1+5 and 2+4 cannot be controlled separately.</summary>
    [Fact]
    public void EffectsAreSymmetric()
    {
        foreach (var mode in Enum.GetValues<PlayerLedMode>())
        {
            var l = new LightingSettings { PlayerLedMode = mode, CustomPlayerLeds = 0b00011 };
            var s = new InputState { L2 = 255, BatteryPercent = 25 };
            Assert.All(Enumerable.Range(0, 600), i =>
                Assert.True(IsSymmetric(LightEffects.PlayerLeds(l, s, i / 60.0, true)), $"{mode}"));
        }

        foreach (var effect in Enum.GetValues<ChargingEffect>())
        {
            var c = new ChargingSettings { Effect = effect };
            Assert.All(Enumerable.Range(0, 600), i =>
            {
                LightEffects.Charging(c, i % 101, i / 60.0, out var leds, true);
                Assert.True(IsSymmetric(leds), $"{effect}");
            });
        }
    }

    [Fact]
    public void CustomSetSwitchesPairs()
    {
        var l = new LightingSettings { CustomPlayerLeds = 0 };
        var vm = new LightingViewModel(
            l, new ChargingSettings(), new Setting<bool>(() => false, _ => { }), () => { }, true);
        Assert.Equal(3, vm.CustomLeds.Length);
        vm.CustomLeds[0].IsOn.Value = true;
        Assert.Equal(0b10001, l.CustomPlayerLeds);
        vm.CustomLeds[0].IsOn.Value = false;
        Assert.Equal(0, l.CustomPlayerLeds);
    }
}
