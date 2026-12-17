// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Xunit;

namespace Dualsmith.Tests;

public class ProblemReportTests
{
    private static string Clean(string text) => ProblemReport.RemovePersonalData(text, @"C:\Users\Al", "Al", "HOME-PC");

    [Theory]
    [InlineData("Path: $.Profiles.00:11:22:AA:bb:CC.Games[0]", "Path: $.Profiles.<address>.Games[0]")]
    [InlineData("00-11-22-AA-BB-CC.json", "<address>.json")]
    [InlineData("serial 001122aabbcc!", "serial <address>!")]
    [InlineData(@"open \\?\hid#vid_054c&pid_0ce6#7&1a2b&0&0000#{4d1e55b2} failed", "open <device> failed")]
    [InlineData(@"HID\VID_054C&PID_0CE6\7&1A2B, gone", "<device>, gone")]
    [InlineData(@"C:\users\al\AppData\x.json", @"<home>\AppData\x.json")]
    [InlineData("al on home-pc", "<name> on <name>")]
    [InlineData("from 192.168.1.7 and 10.0.0.5", "from <network address> and <network address>")]
    public void RemovesPersonalData(string text, string clean) => Assert.Equal(clean, Clean(text));

    [Theory]
    [InlineData("Also calibrated, Windows 10.0.26100.0, hardware 00000513, error 0x800F1000")]
    [InlineData("at Dualsmith.Core.Settings.SettingsStore.PrepareAll(AppSettings)")]
    [InlineData("2026-12-23 17:47:13Z 1.0.0 Settings")]
    public void KeepsOtherText(string text) => Assert.Equal(text, Clean(text));

    [Fact]
    public void ErrorsComeLast()
    {
        Assert.EndsWith("No errors were written down.", ProblemReport.Create(["One"], "", "", "", "", ""));
        Assert.Equal(
            "One\nLast events:\nBoom\nLast errors:\nBang",
            ProblemReport.Create(["One"], "Boom", "Bang\n", "", "", "").ReplaceLineEndings("\n").Replace("\n\n", "\n"));
    }
}
