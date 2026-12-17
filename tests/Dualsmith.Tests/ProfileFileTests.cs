// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json.Nodes;
using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public sealed class ProfileFileTests : IDisposable
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 7];
    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    private string At(params string[] name) => Path.Combine([_folder, .. name]);

    private static GamesViewModel Model(DeviceProfile p) =>
        new(p, id => { GameProfiles.Activate(p, id); return Task.CompletedTask; }, () => { });

    private string Exported()
    {
        var p = new DeviceProfile();
        p.LeftStick.Calibration.CenterX = 111;
        var game = GameProfiles.Add(p, "Race");
        game.Programs = ["race.exe", "race2.exe"];
        game.Icon = "own-1.png";
        Directory.CreateDirectory(At("icons"));
        File.WriteAllBytes(At("icons", "own-1.png"), Png);
        GameProfiles.Activate(p, game.Id);
        // It is active, so the current settings are used.
        p.Lighting.Mode = LightMode.Fire;
        p.LeftStick.Sensitivity = 1.5;
        p.Emulation.Mappings.First(m => m.Source == SourceButton.Cross).Key = new('Q', KeyModifiers.Alt);
        Model(p).Export(game.Id, At("race.json"), At("icons"));

        return At("race.json");
    }

    [Fact]
    public void ExportAndImport()
    {
        var file = Exported();
        // Calibration belongs to the controller.
        Assert.DoesNotContain("Center", File.ReadAllText(file));

        var p = new DeviceProfile();
        var other = GameProfiles.Add(p, "Mine");
        other.Programs = ["RACE.exe"];
        var vm = Model(p);
        Assert.Equal(["race.exe"], vm.Import(file, At("theirs")));

        var game = p.Games[1];
        Assert.Equal(
            ("Race", "race2.exe", LightMode.Fire, 1.5),
            (game.Name, Assert.Single(
                game.Programs), game.Settings.Lighting.Mode, game.Settings.LeftStick!.Sensitivity));
        Assert.Equal(
            new('Q', KeyModifiers.Alt),
            game.Settings.Emulation.Mappings.First(m => m.Source == SourceButton.Cross).Key);
        Assert.Equal(("", game.Id, "RACE.exe"), (p.ActiveGame, vm.Selected, Assert.Single(other.Programs)));
        Assert.Equal(Png, File.ReadAllBytes(At("theirs", game.Icon)));

        vm.Import(file, At("theirs"));
        Assert.Equal(3, p.Games.DistinctBy(g => g.Id).Count());
        // Must not throw.
        _ = vm.All;
    }

    [Fact]
    public async Task CopyExcludesGames()
    {
        var p = new DeviceProfile();
        var vm = Model(p);
        vm.Add("Race", "race.exe");
        vm.Add("Last");
        var first = p.Games[0];

        first.Icon = "own-1.png";
        Directory.CreateDirectory(At("icons"));
        File.WriteAllBytes(At("icons", "own-1.png"), Png);
        await vm.Choose(first.Id);
        // Active, so the change applies to it.
        p.Lighting.Mode = LightMode.Fire;

        vm.Duplicate(first.Id, At("icons"));
        var copy = p.Games[1];
        Assert.Equal(
            [first.Name, $"Race - {Loc.T("games.CopyMark")}", "Last"],
            p.Games.Select(g => g.Name));
        Assert.Equal((copy.Id, first.Id, LightMode.Fire), (vm.Selected, p.ActiveGame, copy.Settings.Lighting.Mode));
        Assert.Empty(copy.Programs);
        Assert.Equal(["race.exe"], first.Programs);
        Assert.NotEqual(first.Icon, copy.Icon);
        Assert.Equal(Png, File.ReadAllBytes(At("icons", copy.Icon)));

        // The two are independent.
        p.Lighting.Mode = LightMode.Rainbow;
        Assert.Equal(LightMode.Fire, copy.Settings.Lighting.Mode);

        // Copies the default settings while a profile is active.
        vm.Duplicate("", At("icons"));
        Assert.Equal(LightMode.Static, p.Games[0].Settings.Lighting.Mode);

        // Copying a copy continues the numbering of the original.
        vm.Duplicate(copy.Id, At("icons"));
        Assert.Equal($"Race - {Loc.T("games.CopyMark")} 2", p.Games.Single(g => g.Id == vm.Selected).Name);

        copy.Name = new string('x', GamesViewModel.LongestName);
        vm.Duplicate(copy.Id, At("icons"));
        vm.Duplicate(copy.Id, At("icons"));
        Assert.Equal(7, p.Games.Select(g => g.Name).Distinct().Count());
        Assert.All(p.Games, g => Assert.True(g.Name.Length <= GamesViewModel.LongestName));
    }

    [Theory]
    [InlineData("Kind", "\"Dualsmith settings\"")]
    [InlineData("Name", "null")]
    [InlineData("Programs", "null")]
    [InlineData("Settings", "null")]
    [InlineData("Settings.Lighting", "null")]
    [InlineData("Settings.Lighting.Color", "null")]
    [InlineData("Settings.Lighting.Mode", "77")]
    [InlineData("Settings.Lighting.Mode", "\"Laser\"")]
    [InlineData("Settings.Lighting.Speed", "1e300")]
    [InlineData("Settings.LeftStick.Curve", "99")]
    [InlineData("Settings.Emulation.Mappings", "[null]")]
    [InlineData("Settings.Emulation.Mappings", "null")]
    [InlineData("Settings.Emulation.LeftTriggerEffect.RawBytes", "\"AQ==\"")]
    [InlineData("Settings.Runs", "12")]
    public void RejectsModifiedFile(string where, string value)
    {
        var root = JsonNode.Parse(File.ReadAllText(Exported()))!;
        var path = where.Split('.');
        var at = path[..^1].Aggregate(root, (node, name) => node[name]!);
        Assert.NotNull(at[path[^1]]);
        at[path[^1]] = JsonNode.Parse(value);
        File.WriteAllText(At("bad.json"), root.ToJsonString());

        var p = new DeviceProfile();
        var error = Assert.Throws<InvalidDataException>(() => Model(p).Import(At("bad.json"), At("theirs")));
        Assert.Equal(Loc.T("games.NotAProfileFile"), error.Message);
        Assert.Empty(p.Games);
    }

    [Fact]
    public void SanitizesNames()
    {
        var root = JsonNode.Parse(File.ReadAllText(Exported()))!;
        root["Programs"] =
            JsonNode.Parse("""["C:\\Games\\race.exe", "..\\x.exe", ".exe", "", null, "X.EXE"]""");
        root["Icon"] = @"..\..\evil.png";
        root["Picture"] = Convert.ToBase64String([1, 2, 3]);
        root["Name"] = new string('a', 500);
        File.WriteAllText(At("odd.json"), root.ToJsonString());

        var p = new DeviceProfile();
        Model(p).Import(At("odd.json"), At("theirs"));
        var game = Assert.Single(p.Games);
        Assert.Equal(["race.exe", "x.exe"], game.Programs);
        Assert.Equal(("", GamesViewModel.LongestName), (game.Icon, game.Name.Length));
        Assert.False(Directory.Exists(At("theirs")));
    }

    [Theory]
    [InlineData(false, "race.exe")]
    [InlineData(true, "race.exe", "hl2_linux", "Game.x86_64")]
    public void KeepsLinuxProgram(bool anyKind, params string[] names) =>
        Assert.Equal(
            names,
            ProfileFile.ProgramNames(
                [@"C:\Games\race.exe", "/home/me/hl2_linux", "Game.x86_64", ".exe", " ", null, "RACE.EXE"], anyKind));
}
