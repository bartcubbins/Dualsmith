// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public class IconFontTests
{
    private static readonly string App = Repository.At("src", "Dualsmith.Windows");
    private static readonly string Icons = Path.Combine(App, "Assets", "Icons.ttf");

    // All characters of a font up to U+FFFF.
    private static HashSet<int> Codes(byte[] font)
    {
        int U16(int at) => BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(at));
        int U32(int at) => BinaryPrimitives.ReadInt32BigEndian(font.AsSpan(at));

        for (var i = 0; i < U16(4); i++)
        {
            var table = 12 + 16 * i;
            if (Encoding.ASCII.GetString(font, table, 4) != "cmap") continue;

            var maps = U32(table + 8);
            // The first one, all of them are identical.
            var map = maps + U32(maps + 8);
            int segments = U16(map + 6) / 2, ends = map + 14, starts = ends + 2 * segments + 2;

            return
            [
                .. Enumerable.Range(0, segments).SelectMany(k =>
                    Enumerable.Range(U16(starts + 2 * k), U16(ends + 2 * k) - U16(starts + 2 * k) + 1))
            ];
        }

        return [];
    }

    [Fact]
    public void GlyphsExistInFont()
    {
        var codes = Codes(File.ReadAllBytes(Icons));
        var used = Directory.EnumerateFiles(App, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs") || f.EndsWith(".xaml"))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"(?:\\u|&#x)([EF][0-9A-Fa-f]{3})"))
            .Select(m => m.Groups[1].Value)
            .Concat(GamesViewModel.Signs)
            .Select(c => Convert.ToInt32(c, 16));

        var charge =
            from level in Enumerable.Range(0, 101)
            from state in Enum.GetValues<ChargingState>()
            let input = new InputState { BatteryPercent = (byte)level, Charging = state }
            select (int)Battery.GetLook(input).Sign[0];

        Assert.Empty(used.Concat(charge).Distinct().Where(c => !codes.Contains(c)).Select(c => c.ToString("X4")));
    }

    [Fact]
    public void OnlyChargingBatteryGlows()
    {
        BatteryLook Of(int percent, ChargingState charging) =>
            Battery.GetLook(new InputState { BatteryPercent = (byte)percent, Charging = charging });

        Assert.Equal(new BatteryLook("\uE870", true), Of(45, ChargingState.Charging));
        Assert.Equal(new BatteryLook("\uEA93", false), Of(100, ChargingState.Full));
        Assert.Equal(new BatteryLook("\uE854", false), Of(45, ChargingState.Discharging));
    }

    /// <summary>
    /// System fonts render arrows and controller buttons in different sizes or not at all, so the app font must contain
    /// all symbols used in texts.
    /// </summary>
    [Fact]
    public void GlyphsInTextsExistInFont()
    {
        var codes = Codes(File.ReadAllBytes(Icons));

        var missing =
            from file in Repository.Sources(".cs", ".xaml", ".json")
            from sign in File.ReadAllText(file)
            where IsSign(sign) && !codes.Contains(sign)
            select $"{sign} {(int)sign:X4} in {Path.GetFileName(file)}";

        Assert.Empty(missing.Distinct());
    }

    /// <summary>Missing letters would fall back to a different system font.</summary>
    [Fact]
    public void FontsCoverAllLanguages()
    {
        var letters = Directory.EnumerateFiles(Repository.At("src", "Dualsmith.Core", "Locales"), "*.json")
            .SelectMany(File.ReadAllText).Where(c => !char.IsControl(c)).ToHashSet();
        var fonts = Directory.GetFiles(Repository.At("src", "Dualsmith.Core", "Assets", "Fonts"), "*.ttf");
        // Geist and Geist Mono in two weights.
        Assert.Equal(4, fonts.Length);

        var missing =
            from font in fonts
            let codes = Codes(File.ReadAllBytes(font))
            from letter in letters
            where !codes.Contains(letter)
            select $"{letter} {(int)letter:X4} in {Path.GetFileName(font)}";

        Assert.Empty(missing);
    }

    // Arrows, and everything from geometric shapes to dingbats.
    private static bool IsSign(char c) => c is >= '\u2190' and <= '\u21FF' or >= '\u25A0' and <= '\u27BF';

    [Fact]
    public void AllTargetsCanBeMapped()
    {
        Assert.Equal(
            Enum.GetValues<VirtualButton>().Order(), EmulationViewModel.TargetGrid.Select(t => t.Button).Order());
        Assert.Equal(0, EmulationViewModel.TargetGrid.Sum(t => t.Places) % 4);
    }
}
