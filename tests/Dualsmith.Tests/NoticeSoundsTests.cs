// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Audio;
using Xunit;

namespace Dualsmith.Tests;

public class NoticeSoundsTests
{
    private const int Header = 44;

    [Theory]
    [InlineData(NoticeKind.Connection, NoticeLight.Blue, "connected")]
    [InlineData(NoticeKind.Connection, NoticeLight.Off, "disconnected")]
    [InlineData(NoticeKind.Battery, NoticeLight.Red, "low")]
    [InlineData(NoticeKind.Battery, NoticeLight.Green, "charged")]
    [InlineData(NoticeKind.Games, NoticeLight.Red, "news")]
    [InlineData(NoticeKind.Phone, NoticeLight.Blue, "news")]
    [InlineData(NoticeKind.Update, NoticeLight.Blue, "news")]
    [InlineData(NoticeKind.Microphone, NoticeLight.Red, "news")]
    [InlineData(NoticeKind.Microphone, NoticeLight.Green, "news")]
    public void KindsHaveSounds(NoticeKind kind, NoticeLight light, string sound)
    {
        Assert.Equal(sound, NoticeSounds.GetName(new(kind, "A", "", "", light)));
        Assert.True(File.Exists(GetFile(sound)));
    }

    [Theory]
    [InlineData("connected")]
    [InlineData("disconnected")]
    [InlineData("low")]
    [InlineData("charged")]
    [InlineData("news")]
    public void SoundLengthAndLevel(string sound)
    {
        var file = File.ReadAllBytes(GetFile(sound));
        var samples = new short[(file.Length - Header) / sizeof(short)];
        Buffer.BlockCopy(file, Header, samples, 0, samples.Length * sizeof(short));

        // Standard format supported by all systems.
        Assert.Equal(SoundRecording.Wav(samples), file);
        Assert.InRange(samples.Length, 1, SoundRecording.SampleRate * 3 / 2);
        Assert.InRange(samples.Max(s => Math.Abs((int)s)), short.MaxValue / 5, short.MaxValue / 2);
        Assert.InRange(Math.Abs((int)samples[0]), 0, 10);
        Assert.InRange(Math.Abs((int)samples[^1]), 0, 10);
    }

    [Theory]
    [InlineData("Dualsmith.Windows")]
    [InlineData("Dualsmith.Linux")]
    public void SoundFilesAreIncluded(string app)
    {
        var project = File.ReadAllText(Repository.At("src", app, app + ".csproj"));
        Assert.Contains(@"Assets\Sounds\*.wav", project, StringComparison.Ordinal);
    }

    private static string GetFile(string sound) =>
        Repository.At("src", "Dualsmith.Core", "Assets", "Sounds", sound + ".wav");
}
