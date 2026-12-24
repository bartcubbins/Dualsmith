// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Drawing;
using System.Numerics;
using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.Emulation;
using Dualsmith.Platform;
using Dualsmith.ScreenLight;
using Xunit;

namespace Dualsmith.Tests;

/// <summary>Parts of the Linux app that can be tested on any system.</summary>
public class LinuxTests
{
    [Theory]
    [InlineData("7.4.0.0", null, false)]
    [InlineData("7.3.9.0", "7.4", false)]
    [InlineData("7.4.0.0", "7.4", true)]
    [InlineData("8.0.0.0", "7.4", true)]
    public void KernelPatchVersion(string kernel, string? since, bool isThere) =>
        Assert.Equal(isThere, KernelPatch.IsIn(new Version(kernel), since == null ? null : new Version(since)));

    [Fact]
    public void KernelWarningText()
    {
        Assert.Contains(Loc.T("sound.FixIsOnItsWay"), KernelPatch.GetText(null));
        Assert.Contains(Loc.F("sound.FixIsInLinux", "7.4"), KernelPatch.GetText(new Version(7, 4)));
    }

    [Theory]
    [InlineData("HID_ID=0003:0000054C:00000CE6", true)]
    [InlineData("HID_ID=0005:0000054C:00000DF2", true)]  // Bluetooth, Edge
    [InlineData("HID_ID=0003:0000054C:000009CC", false)] // DualShock 4
    [InlineData("HID_ID=0003:0000045E:00000CE6", false)]
    [InlineData("HID_ID=0003:0000054C", false)]
    [InlineData("HID_ID=:zz:zz", false)]
    [InlineData("HID_NAME=DualSense Wireless Controller", false)]
    public void ParsesDeviceId(string line, bool isPad) =>
        Assert.Equal(isPad, SystemFiles.IsPadLine(line));

    [Fact]
    public void BuildsPipeWireFormat()
    {
        const uint format = 0x40003, list = 3, kind = 1, size = 0x20003;
        var pod = new Pod(format, list)
            .With(kind, Pod.Id, 2)
            .With(size, Pod.Rectangle, Pod.ChoiceKind.Range, 1920, 1080, 1, 1, 4096, 4096)
            .ToBytes();
        uint[] expected =
        [
            88, 15, format, list,
            kind, 0, 4, Pod.Id, 2, 0,
            size, 0, 40, 19, 1, 0, 8, Pod.Rectangle, 1920, 1080, 1, 1, 4096, 4096
        ];

        Assert.Equal(expected, pod.Chunk(4).Select(n => BinaryPrimitives.ReadUInt32LittleEndian(n)));
        Assert.Equal(pod.Length, Pod.GetSize(pod));
        Assert.Equal([2u], Pod.Find(pod, kind));
        // Without the leftovers of the choice.
        Assert.Equal([1920u, 1080u], Pod.Find(pod, size));
        Assert.Empty(Pod.Find(pod, 7));
    }

    /// <summary>Offsets from linux/uhid.h.</summary>
    [Fact]
    public void UhidCreateMessage()
    {
        var message = HidMessages.Create("Pad", "AA:BB", (0x054C, 0x05C4, 0x0100), [1, 2, 3]);

        Assert.Equal((280 + 3, 280 + 4096), (message.Length, HidMessages.Longest));
        Assert.Equal(11, message[0]);
        Assert.Equal("Pad\0"u8, message.AsSpan(4, 4));
        Assert.Equal("AA:BB\0"u8, message.AsSpan(196, 6));
        Assert.Equal([3, 0, 3, 0, 0x4C, 5, 0, 0, 0xC4, 5, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 1, 2, 3], message[260..]);
        Assert.Equal([12, 0, 0, 0, 3, 0, 1, 8, 9], HidMessages.Input(1, [8, 9]));
    }

    [Fact]
    public void UhidGetReportReply()
    {
        byte[] question = [9, 0, 0, 0, 7, 1, 0, 0, 0x12, 0];

        Assert.Equal((0x107u, (byte)0x12), HidMessages.Question(question));
        Assert.Equal([10, 0, 0, 0, 7, 1, 0, 0, 0, 0, 2, 0, 0x12, 5], HidMessages.Answer(0x107, [0x12, 5]));
        Assert.Equal([10, 0, 0, 0, 7, 0, 0, 0, 5, 0, 0, 0], HidMessages.Answer(7, null));
        Assert.Equal([14, 0, 0, 0, 7, 0, 0, 0, 0, 0], HidMessages.Taken(7));
    }

    [Fact]
    public void UhidOutputReports()
    {
        var message = new byte[HidMessages.Longest];
        message[0] = 6;
        (message[4], message[5], message[4 + 4096]) = (5, 1, 2);
        Assert.Equal([5, 1], HidMessages.Sent(message).ToArray());

        message = new byte[HidMessages.Longest];
        (message[0], message[9], message[10], message[12], message[13]) = (13, 1, 2, 5, 3);
        Assert.Equal([5, 3], HidMessages.Sent(message).ToArray());

        // Write to the mapped memory.
        message[9] = 0;
        Assert.Empty(HidMessages.Sent(message).ToArray());
    }

    [Fact]
    public void DualShockReportDescriptor()
    {
        var reports = new HidReports(VirtualDualShock4.ReportDescriptor);

        Assert.Equal((1, 5), (reports.UsagePage, reports.Usage));
        Assert.Equal((Ds4Report.Length + 1, 32), (reports.LongestInput, reports.LongestOutput));

        var pad = new VirtualDualShock4(null, null);
        foreach (byte id in new byte[] { 0x02, 0x12, 0xA3 })
        {
            Assert.Equal((id, reports.FeatureLength(id)), (pad.Feature(id)![0], pad.Feature(id)!.Length));
        }

        Assert.Null(pad.Feature(0x81));
    }

    [Fact]
    public void PicksFirstFreeHighSpeedPort()
    {
        string[] status =
        [
            "hub port sta spd dev      sockfd local_busid",
            "hs  0000 006 003 054f0a36 000060 1-1",
            "ss  0001 004 000 00000000 000000 0-0",
            "hs  0002 004 000 00000000 000000 0-0",
            "hs  0003 004 000 00000000 000000 0-0"
        ];
        Assert.Equal(2, SystemFiles.FreePort(status));
        Assert.Throws<IOException>(() => SystemFiles.FreePort(status[..3]));
    }

    [Theory]
    [InlineData("/opt/Dualsmith/Dualsmith", "\"/opt/Dualsmith/Dualsmith\"")]
    [InlineData("/home/me/my apps/100%", "\"/home/me/my apps/100%%\"")]
    [InlineData("/a$b", """
        "/a\\$b"
        """)]
    public void QuotesAutostartPath(string program, string quoted) =>
        Assert.Contains(
            $"\nExec={quoted} --autostart",
            SystemFiles.AutostartEntry(program, "--autostart").ReplaceLineEndings("\n"));

    [Theory]
    [InlineData("/tmp/.mount_a/usr/Dualsmith", "/home/me/D.AppImage", "/tmp/.mount_a", "/home/me/D.AppImage")]
    [InlineData("/usr/lib/dualsmith/Dualsmith", "/home/me/Other.AppImage", "/tmp/.mount_a", null)]
    [InlineData("/tmp/.mount_ab/Dualsmith", "/home/me/Other.AppImage", "/tmp/.mount_a", null)]
    [InlineData("/usr/lib/dualsmith/Dualsmith", null, null, null)]
    public void AutostartUsesAppImagePath(string process, string? image, string? mounted, string? file) =>
        Assert.Equal(file ?? process, SystemFiles.ProgramFile(process, image, mounted));

    [Fact]
    public void AutostartKeepsOtherEntries()
    {
        const string old = "[Desktop Entry]\nExec=\"/old\" --autostart\nX-GNOME-Autostart-enabled=false\n";
        Assert.Equal(old.Replace("/old", "/new"), SystemFiles.WithProgram(old, "/new", "--autostart"));
    }

    [Fact]
    public void KeyCodesAreUnique()
    {
        Assert.Equal(30, KeyCodes.FromWindows('A'));
        Assert.Equal(11, KeyCodes.FromWindows('0'));
        // F12
        Assert.Equal(88, KeyCodes.FromWindows(0x7B));
        Assert.Equal(0, KeyCodes.FromWindows(0xFF));

        // Only the left Shift, Ctrl and Alt have two codes: with and without a side.
        int[] letters = [.. Enumerable.Range('A', 26), .. Enumerable.Range('0', 10), .. Enumerable.Range(0x60, 0x20)];
        var places = letters.Select(KeyCodes.FromWindows).Where(k => k != 0).ToList();
        Assert.Equal(places.Count, places.Distinct().Count());
    }

    [Fact]
    public void ReportLengths()
    {
        byte[] description =
        [
            0x05, 0x01, 0x09, 0x05, 0xA1, 0x01,             // a gamepad
            0x85, 0x01, 0x75, 0x08, 0x95, 0x06, 0x81, 0x02, // input 1: six bytes...
            0x75, 0x04, 0x95, 0x01, 0x81, 0x42,             // ...and four bits
            0x85, 0x02, 0x75, 0x08, 0x95, 0x2F, 0x91, 0x02, // output 2: 47 bytes
            0x85, 0x05, 0x95, 0x28, 0xB1, 0x02,             // feature 5: 40 bytes
            0xC0
        ];
        var reports = new HidReports(description);

        Assert.Equal((1, 5), (reports.UsagePage, reports.Usage));
        Assert.Equal((8, 48, 41), (reports.LongestInput, reports.LongestOutput, reports.LongestFeature));
        Assert.Equal((41, 0), (reports.FeatureLength(5), reports.FeatureLength(6)));
    }

    /// <summary>The descriptor comes from a device and cannot be trusted.</summary>
    [Fact]
    public void HandlesTruncatedDescriptor()
    {
        var reports = new HidReports([0x85, 0x01, 0x95, 0x06, 0xFE, 0x27]);
        Assert.Equal(0, reports.LongestInput);
    }

    [Fact]
    public void VibrationExpires()
    {
        var rumble = new RumbleEffects();
        rumble.Store(1, 0x8000, 0x4000, 100, 0);
        // Twice.
        rumble.Play(1, 2, 1000);

        Assert.Equal((0x80, 0x40), rumble.At(1000));
        Assert.Equal(200, rumble.NextChange(1000));
        Assert.Equal((0x80, 0x40), rumble.At(1199));
        Assert.Equal((0, 0), rumble.At(1200));
        Assert.Equal(-1, rumble.NextChange(1200));
    }

    [Fact]
    public void EffectsAddUp()
    {
        var rumble = new RumbleEffects();
        // Without an end.
        rumble.Store(1, 0xC000, 0, 0, 0);
        rumble.Store(2, 0xC000, 0x2000, 0, 50);
        rumble.Play(1, 1, 0);
        rumble.Play(2, 1, 0);

        Assert.Equal((0xC0, 0), rumble.At(0));
        Assert.Equal(50, rumble.NextChange(0));
        Assert.Equal((0xFF, 0x20), rumble.At(50));

        rumble.Remove(1);
        rumble.Play(2, 0, 60);
        Assert.Equal((0, 0), rumble.At(60));
    }

    [Fact]
    public void FindsWallpaperOfScreen()
    {
        string[] settings =
        [
            "[Containments][1]", "lastScreen=1", "wallpaperplugin=org.kde.image",
            "[Containments][1][Wallpaper][org.kde.image][General]", "Image=file:///second.png",
            "[Containments][2]", "lastScreen=0", "wallpaperplugin=org.kde.image", // panels have no wallpaper
            "[Containments][3]", "lastScreen=0", "wallpaperplugin=org.kde.slideshow",
            "[Containments][3][Wallpaper][org.kde.slideshow][General]", "Image=/first.png",
            "[Containments][4]", "lastScreen=2", "wallpaperplugin=org.kde.color",
            "[Containments][4][Wallpaper][org.kde.color][General]", "Image=/old.png"
        ];

        Assert.Equal("/first.png", Wallpaper.Read(settings, 0));
        Assert.Equal("file:///second.png", Wallpaper.Read(settings, 1));
        // This one only has a colour.
        Assert.Equal("file:///second.png", Wallpaper.Read(settings, 2));
        Assert.Null(Wallpaper.Read([], 0));
    }

    [Fact]
    public void PicksWallpaperByAspectRatio()
    {
        var folder = Directory.CreateTempSubdirectory("wall paper").FullName;
        try
        {
            foreach (var name in new[] { "images/1440x2960", "images/7680x2160", "images/5120x2880",
                "images/1920x1080", "images_dark/3840x2160" })
            {
                var file = Path.Combine(folder, "contents", name + ".png");
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, "");
            }

            var place = new Uri(folder + "/").AbsoluteUri;
            Assert.EndsWith("images/1920x1080.png", Found(16 / 9.0, isDark: false));
            Assert.EndsWith("images/1440x2960.png", Found(0.5, isDark: false));
            Assert.EndsWith("images_dark/3840x2160.png", Found(16 / 9.0, isDark: true));
            Assert.Null(Wallpaper.PictureIn(folder + "/nothing", 1, isDark: false));

            // This test also runs on Windows, which uses the other separator.
            string? Found(double shape, bool isDark) =>
                Wallpaper.PictureIn(place, shape, isDark)?.Replace('\\', '/');
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData(1, 0, 0)]
    [InlineData(1, 1, 1)]
    [InlineData(0, 0, 0)]
    [InlineData(0.1, 0.3, 0.9)]
    public void MicaBrightness(float red, float green, float blue)
    {
        foreach (var (isDark, gray) in new[] { (true, 0x20 / 255f), (false, 0xF3 / 255f) })
        {
            var c = MicaColor.Tint(new Vector3(red, green, blue), isDark);
            Assert.Equal(gray, 0.3f * c.X + 0.59f * c.Y + 0.11f * c.Z, 0.002f);
            Assert.InRange(MathF.Min(c.X, MathF.Min(c.Y, c.Z)), 0, 1);
            Assert.InRange(MathF.Max(c.X, MathF.Max(c.Y, c.Z)), 0, 1);
        }
    }

    [Theory]
    [InlineData(false)]                           // no setting: only a fullscreen app
    [InlineData(true, "Until=2027,12,26,16,0,0")] // for good is a year
    [InlineData(true, "Until=2026,12,26,16,0,0.5")]
    [InlineData(false, "Until=2026,12,26,15,59,59.999")]
    [InlineData(true, "WhenFullscreen=true", "Until=2026,12,26,17,0,0")]
    [InlineData(true, "WhenFullscreen=false")]    // so there must be another reason
    [InlineData(true, "Until=2026,12,28,0,0,0,UTC")]
    [InlineData(false, "Until=2026,12,24,23,0,0,UTC")]
    [InlineData(false, "Until=")]
    [InlineData(false, "Until=2026,13,40,16,0,0")]
    [InlineData(false, "[Other]", "Until=2027,12,26,16,0,0")]
    public void DoNotDisturbIgnoresGames(bool isWanted, params string[] lines)
    {
        string[] settings = ["[Applications][discord]", "Seen=true", "", "[DoNotDisturb]", .. lines];

        Assert.Equal(isWanted, PlasmaNotices.IsQuietWanted(settings, new DateTime(2026, 12, 26, 16, 0, 0)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(7.5, "[Notifications]", "PopupTimeout=7500")]
    [InlineData(null, "[Notifications]", "PopupTimeout=0")]
    [InlineData(null, "[Notifications]", "PopupTimeout=long")]
    [InlineData(null, "[Jobs]", "PopupTimeout=7500")]
    public void UsesPlasmaNotificationTime(double? seconds, params string[] lines) =>
        Assert.Equal(seconds, PlasmaNotices.Seconds(lines));

    [Fact]
    public void BlurRegionExcludesCorners()
    {
        const int radius = 8;
        var all = BlurRegion.Create(new Rectangle(12, 12, 100, 60), radius, new Size(124, 84));

        Assert.DoesNotContain(all, r => r.Contains(new Point(12, 12)) || r.Contains(new Point(111, 71)));
        Assert.Contains(all, r => r.Contains(new Point(12, 40)));
        Assert.Contains(all, r => r.Contains(new Point(60, 12)));
        // Each line once.
        Assert.Equal(60, all.Sum(r => r.Height));

        // First partly off-screen, then completely visible.
        var half = BlurRegion.Create(new Rectangle(74, 12, 100, 60), radius, new Size(124, 84));
        Assert.Equal(124, half.Max(r => r.Right));
        Assert.Empty(BlurRegion.Create(new Rectangle(124, 12, 100, 60), radius, new Size(124, 84)));
    }

    [Theory]
    [InlineData(30, 30, true)]
    [InlineData(30, 20, true)] // child process
    [InlineData(30, 10, true)] // grandchild
    [InlineData(20, 30, false)]
    [InlineData(40, 10, false)]
    [InlineData(0, 10, false)] // the sound server does not report the process
    public void MatchesSoundOfChildProcesses(int process, int program, bool isPart)
    {
        var folder = Directory.CreateTempSubdirectory("dualsmith-processes");
        try
        {
            foreach (var (id, parent) in new[] { (10, 1), (20, 10), (30, 20), (40, 1) })
            {
                Directory.CreateDirectory($"{folder.FullName}/{id}");
                File.WriteAllText($"{folder.FullName}/{id}/stat", $"{id} (a (strange) name) S {parent} 1 1");
            }

            Assert.Equal(isPart, new RunningPrograms(folder.FullName).IsPartOf(process, program));
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
