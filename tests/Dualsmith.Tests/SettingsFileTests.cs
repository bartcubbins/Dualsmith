// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json;
using System.Text.Json.Nodes;
using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;
using Xunit;

namespace Dualsmith.Tests;

public sealed class SettingsFileTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    private string At(params string[] name) => Path.Combine([_folder, .. name]);

    private void Write(string name, string text) => File.WriteAllText(At(name), text);

    [Fact]
    public void ExportIncludesPictures()
    {
        Directory.CreateDirectory(At("icons"));
        File.WriteAllBytes(At("icons", "race.png"), [1, 2, 3]);
        var s = new AppSettings { Theme = "Dark", DemoPads = 2, ChosenPad = "AA:CC" };
        s.Remote.Phones.Add(new RemotePhone());
        s.Profiles["AA:BB"] = new DeviceProfile { Name = "Mine", UsualIcon = "race.png" };
        s.Profiles["AA:CC"] = new DeviceProfile { UsualIcon = @"..\secret.png" };
        s.Profiles["02:DE:50:00:00:01"] = new DeviceProfile();
        SettingsFile.Export(At("all.json"), s, At("icons"));
        // The settings in use are not affected.
        Assert.Equal((2, 1, 3), (s.DemoPads, s.Remote.Phones.Count, s.Profiles.Count));

        var here = new AppSettings { DemoPads = 1, ChosenPad = "AA:DD" };
        var file = SettingsFile.Read(At("all.json"), here);
        Assert.Equal(("Dark", 1, 0), (file.Settings!.Theme, file.Settings.DemoPads, file.Settings.Remote.Phones.Count));
        // Selected on this computer.
        Assert.Equal("AA:DD", file.Settings.ChosenPad);
        Assert.Equal(["AA:BB", "AA:CC"], file.Settings.Profiles.Keys);
        Assert.Equal("Mine", file.Settings.Profiles["AA:BB"].Name);

        // A manipulated file.
        file.Pictures[@"..\evil.png"] = [6];
        file.WritePictures(At("new"));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(At("new", "race.png")));
        Assert.False(File.Exists(At("evil.png")));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{ "Kind": "something", "Settings": {} }""")]
    [InlineData("""{ "Kind": "Dualsmith settings" }""")]
    [InlineData("""{ "Kind": "Dualsmith settings", "Settings": { "Profiles": null } }""")]
    [InlineData("""{ "Kind": "Dualsmith settings", "Settings": { "Profiles": { "AA:BB": { "Emulation": null } } } }""")]
    public void RejectsOtherFile(string text)
    {
        Write("other.json", text);
        var error = Assert.Throws<InvalidDataException>(() => SettingsFile.Read(At("other.json"), new AppSettings()));
        Assert.Equal(Loc.T("settings.NotASettingsFile"), error.Message);
    }

    [Fact]
    public void DetectsFirstStart()
    {
        var store = new SettingsStore(_folder);
        Assert.True(store.IsNew);
        store.SaveNow();
        Assert.False(new SettingsStore(_folder).IsNew);
    }

    [Fact]
    public void ReplaceIsNotOverwritten()
    {
        var store = new SettingsStore(_folder);
        store.Settings.Theme = "Dark";
        store.Replace(new AppSettings { Theme = "Light" });
        // The app saves once more when it exits.
        store.SaveNow();
        Assert.Equal("Light", new SettingsStore(_folder).Settings.Theme);
        Assert.Contains("Dark", File.ReadAllText(At("settings-before.json")));

        var reset = new SettingsStore(_folder);
        reset.Replace(null);
        reset.SaveNow();
        var first = new SettingsStore(_folder);
        Assert.Equal(("Default", true), (first.Settings.Theme, first.IsNew));
        Assert.Contains("Light", File.ReadAllText(At("settings-before.json")));
    }

    [Fact]
    public void SplitFilesRoundTrip()
    {
        var store = new SettingsStore(_folder);
        var old = store.Settings;
        (old.Theme, old.ChosenPad) = ("Dark", "AA:BB");
        old.OwnSkins = [PadSkin.Find("red") with { Id = "own-1", Name = "Mine" }];
        old.Remote.Phones.Add(new RemotePhone { Id = "1" });
        old.Profiles["AA:BB"] = new DeviceProfile { Name = "First" };
        old.Profiles[@"\\?\hid#vid_054c&pid_0ce6"] = new DeviceProfile { Name = "Second" };

        var all = JsonSerializer.Serialize(old, AppJson.Default.AppSettings);
        store.SaveNow();
        Assert.Equal(
            ["colors.json", "phones.json", "settings.json", "state.json"],
            Directory.GetFiles(_folder).Select(Path.GetFileName).Order());
        Assert.Equal(2, Directory.GetFiles(At("controllers")).Length);
        Assert.True(File.Exists(At("controllers", "AA-BB.json")));
        Assert.DoesNotContain("Profiles", File.ReadAllText(At("settings.json")));

        var s = new SettingsStore(_folder).Settings;
        Assert.Equal(("First", "Second"), (s.Profiles["AA:BB"].Name, s.Profiles[@"\\?\hid#vid_054c&pid_0ce6"].Name));

        // All properties are stored in exactly one file.
        Assert.True(JsonNode.DeepEquals(
            JsonNode.Parse(all), JsonSerializer.SerializeToNode(s, AppJson.Default.AppSettings)));
    }

    [Fact]
    public void WritesOnlyChangedFile()
    {
        var store = new SettingsStore(_folder);
        store.GetProfile("AA:BB").Name = "First";
        store.GetProfile("AA:CC").Name = "Second";
        store.SaveNow();
        store = new SettingsStore(_folder);

        string[] files = ["settings.json", "state.json", "colors.json", "phones.json", @"controllers\AA-BB.json"];
        foreach (var file in files)
        {
            File.Delete(At(file.Split('\\')));
        }

        store.GetProfile("AA:CC").Name = "Other";
        store.SaveNow();
        Assert.Empty(Directory.GetFiles(_folder));
        Assert.Equal("AA-CC.json", Path.GetFileName(Assert.Single(Directory.GetFiles(At("controllers")))));

        store.RemoveProfiles(key => key == "AA:CC");
        store.SaveNow();
        Assert.Empty(Directory.GetFiles(At("controllers")));
    }

    [Fact]
    public void DamagedFileDoesNotAffectOthers()
    {
        var store = new SettingsStore(_folder);
        store.Settings.Theme = "Dark";
        store.GetProfile("AA:BB").Name = "First";
        store.GetProfile("AA:CC").Name = "Second";
        store.SaveNow();
        File.WriteAllText(At("controllers", "AA-BB.json"), "{ oops");

        store = new SettingsStore(_folder);
        Assert.Equal(("Dark", "Second"), (store.Settings.Theme, Assert.Single(store.Settings.Profiles).Value.Name));
        Assert.Equal("{ oops", File.ReadAllText(At("controllers", "AA-BB.json.broken")));
    }

    [Fact]
    public void LoadsBackup()
    {
        var store = new SettingsStore(_folder);
        store.Settings.Theme = "Dark";
        store.GetProfile("AA:BB").Name = "First";
        store.Replace(null);
        Assert.Equal("settings-before.json", Path.GetFileName(Assert.Single(Directory.GetFiles(_folder))));

        var before = SettingsFile.Read(At("settings-before.json"), new AppSettings()).Settings!;
        Assert.Equal(("Dark", "First"), (before.Theme, before.Profiles["AA:BB"].Name));
    }

    [Theory]
    [InlineData("{ oops")]
    [InlineData("""{ "Theme": "Dark", "Profiles": { "AA:BB": null } }""")]
    [InlineData("""{ "Theme": "Dark", "Remote": null }""")]
    public void DamagedFileIsSetAside(string text)
    {
        Write("settings.json", text);
        var store = new SettingsStore(_folder);
        Assert.Equal(("Default", 0), (store.Settings.Theme, store.Settings.Profiles.Count));
        Assert.Equal(text, File.ReadAllText(At("settings.json.broken")));
        store.SaveNow();
        Assert.Equal("Default", new SettingsStore(_folder).Settings.Theme);
    }

    [Fact]
    public void UnreadableFileIsNotOverwritten()
    {
        var store = new SettingsStore(_folder);
        store.Settings.Theme = "Dark";
        store.SaveNow();

        using (File.Open(At("settings.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            store = new SettingsStore(_folder);
        }

        store.SaveNow();
        Assert.Equal("Dark", new SettingsStore(_folder).Settings.Theme);
    }

    [Fact]
    public void ConcurrentSaves()
    {
        var store = new SettingsStore(_folder);
        Parallel.For(0, 60, i =>
        {
            store.GetProfile($"AA:{i:00}");
            store.SaveNow();

            if (i == 30)
            {
                store.Replace(new AppSettings { Theme = "Light" });
            }
        });
        store.SaveNow();
        Assert.Equal("Light", new SettingsStore(_folder).Settings.Theme);
        Assert.False(File.Exists(At("settings.json.tmp")));
    }
}

public class ProfileDraftTests
{
    [Fact]
    public void DraftIsNotApplied()
    {
        var p = new DeviceProfile();
        var saves = 0;
        p.Lighting.Mode = LightMode.Rainbow;
        var game = GameProfiles.Add(p, "Race");
        var draft = new ProfileDraft(p, game.Id, () => saves++);

        draft.Profile.Lighting.Mode = LightMode.Fire;
        draft.Profile.LeftStick.Sensitivity = 1.5;
        draft.Profile.LeftStick.Calibration.CenterX = 121;
        Assert.Equal(
            (LightMode.Rainbow, 1d, 127.5),
            (p.Lighting.Mode, p.LeftStick.Sensitivity, p.LeftStick.Calibration.CenterX));

        draft.Save();
        Assert.Equal((LightMode.Rainbow, 1d, 1), (p.Lighting.Mode, p.LeftStick.Sensitivity, saves));
        // Belongs to the controller.
        Assert.Equal(121, p.LeftStick.Calibration.CenterX);
        GameProfiles.Activate(p, game.Id);
        Assert.Equal((LightMode.Fire, 1.5), (p.Lighting.Mode, p.LeftStick.Sensitivity));
    }

    [Fact]
    public void EditsDefaultProfileDuringGame()
    {
        var p = new DeviceProfile();
        var game = GameProfiles.Add(p, "Race");
        GameProfiles.Activate(p, game.Id);
        var draft = new ProfileDraft(p, "", () => { });
        draft.Profile.Lighting.Mode = LightMode.Fire;
        draft.Save();
        Assert.NotEqual(LightMode.Fire, p.Lighting.Mode);
        GameProfiles.Activate(p, "");
        Assert.Equal(LightMode.Fire, p.Lighting.Mode);
    }

    [Fact]
    public void ActivatedDraftIsApplied()
    {
        var p = new DeviceProfile();
        var game = GameProfiles.Add(p, "Race");
        var draft = new ProfileDraft(p, game.Id, () => { });
        GameProfiles.Activate(p, game.Id);
        draft.Profile.Lighting.Mode = LightMode.Fire;
        draft.Save();
        Assert.Equal(LightMode.Fire, p.Lighting.Mode);
    }
}
