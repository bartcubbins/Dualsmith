// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json;
using Dualsmith.Core;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public class GameProfileTests
{
    [Fact]
    public void SwitchKeepsObjects()
    {
        var p = new DeviceProfile();
        var light = p.Lighting;
        var emulation = p.Emulation;
        var trigger = p.Emulation.LeftTriggerEffect;
        p.LeftStick.Calibration.CenterX = 120;

        var game = GameProfiles.Add(p, "Race");
        Assert.True(GameProfiles.Activate(p, game.Id));
        Assert.False(GameProfiles.Activate(p, game.Id));

        // Changes now apply to the profile of the game.
        p.Lighting.Mode = LightMode.Fire;
        p.Emulation.Mappings.First(m => m.Source == SourceButton.Cross).Key = new('Q', KeyModifiers.Alt);
        p.Emulation.LeftTriggerEffect.Type = TriggerEffectType.Bow;
        p.LeftStick.Sensitivity = 1.5;
        p.LeftStick.Calibration.CenterX = 121;
        p.Runs = EmulationTarget.Xbox360;

        GameProfiles.Activate(p, "");
        Assert.Equal(
            (LightMode.Static, TriggerEffectType.Off, 1.0, EmulationTarget.None),
            (p.Lighting.Mode, p.Emulation.LeftTriggerEffect.Type, p.LeftStick.Sensitivity, p.Runs));
        Assert.Equal(default, p.Emulation.Mappings.First(m => m.Source == SourceButton.Cross).Key);
        // Calibration belongs to the controller, not to the profile.
        Assert.Equal((121.0, null), (p.LeftStick.Calibration.CenterX, p.Usual));

        GameProfiles.Activate(p, game.Id);
        Assert.Equal(
            (LightMode.Fire, TriggerEffectType.Bow, 1.5, EmulationTarget.Xbox360),
            (p.Lighting.Mode, p.Emulation.LeftTriggerEffect.Type, p.LeftStick.Sensitivity, p.Runs));
        Assert.Equal(new('Q', KeyModifiers.Alt), p.Emulation.Mappings.First(m => m.Source == SourceButton.Cross).Key);
        Assert.Same(light, p.Lighting);
        Assert.Same(emulation, p.Emulation);
        Assert.Same(trigger, p.Emulation.LeftTriggerEffect);
    }

    [Fact]
    public void RoundTripWithUnknownProfile()
    {
        var p = new DeviceProfile();
        var game = GameProfiles.Add(p, "Race");
        game.Programs = ["race.exe"];
        GameProfiles.Activate(p, game.Id);
        p.Lighting.Mode = LightMode.Ocean;

        var app = new AppSettings { Profiles = { ["A"] = p } };
        var read = JsonSerializer.Deserialize(
            JsonSerializer.Serialize(app, AppJson.Default.AppSettings), AppJson.Default.AppSettings)!.Profiles["A"];
        Assert.Equal(
            (game.Id, LightMode.Ocean, LightMode.Static),
            (read.ActiveGame, read.Lighting.Mode, read.Usual!.Lighting.Mode));
        Assert.Equal(StickFeel.From(new StickSettings()), read.Games[0].Settings.LeftStick);
        GameProfiles.Activate(read, "gone");
        Assert.Equal(("", LightMode.Static), (read.ActiveGame, read.Lighting.Mode));
        Assert.Equal(LightMode.Ocean, read.Games[0].Settings.Lighting.Mode);
        GameProfiles.Remove(read, game.Id);
        Assert.Empty(read.Games);
    }

    private readonly HashSet<int> _running = [1, 2, 3];
    private readonly GameSwitch _switch = new();

    private readonly GameProfile[] _games =
    [
        new() { Id = "r", Programs = ["race.exe"] },
        new() { Id = "s", Programs = ["shoot.exe", "Other.exe"] },
        new() { Id = "h" }
    ];

    private double _time;

    private string Step(int process = 9, string name = "browser.exe", double wait = 1.5) =>
        _switch.Step(_time += wait, new(process, name), _running.Contains, _games);

    [Fact]
    public void GameActivatesProfile()
    {
        Assert.Equal("", Step());
        Assert.Equal("r", Step(1, "RACE.EXE"));
        // Switched to the browser.
        Assert.Equal("r", Step());
        _running.Remove(1);
        // May be restarting.
        Assert.Equal("r", Step());
        Assert.Equal("r", Step(2, "race.exe"));
        _running.Remove(2);
        Step();
        Assert.Equal("", Step(wait: 5));
        Assert.Equal("s", Step(3, "other.exe"));
    }

    [Fact]
    public void ManualChoiceWins()
    {
        _switch.Choose("h");
        Assert.Equal("h", Step());
        // This game has its own profile.
        Assert.Equal("r", Step(1, "race.exe"));
        _switch.Choose("");
        Assert.Equal("", Step(1, "race.exe"));
        Assert.Equal("", Step());
        _running.Remove(1);
        Step();
        Assert.Equal("h", Step(wait: 5));
    }

    [Fact]
    public async Task AddsAndRemovesProfiles()
    {
        var p = new DeviceProfile();
        var saved = 0;
        var vm = new GamesViewModel(p, id =>
        {
            GameProfiles.Activate(p, id);
            return Task.CompletedTask;
        }, () => saved++);
        Assert.False(vm.HasGames);
        vm.Add("  A game with a very long name that does not fit anywhere  ", "a.exe");
        vm.Add("B", "b.exe");
        vm.Add("");
        Assert.Equal(
            ["games.Usual", "A game with a very long name that does", "B", Loc.F("games.NewName", 3)],
            vm.Choices.Select(c => c.Name));
        vm.AddProgram(vm.Games[1].Id, "A.exe");
        // A game belongs to a single profile.
        Assert.Equal([0, 2, 0], vm.Games.Select(g => g.Programs.Count));
        vm.RemoveProgram(vm.Games[1].Id, "b.exe");
        Assert.Equal(["A.exe"], vm.Games[1].Programs);

        await vm.Choose(vm.Games[1].Id);
        Assert.Equal((p.Games[1].Id, true), (vm.Active.Value, vm.Games[1].IsOn));
        var changes = 0;
        vm.PropertyChanged += (_, _) => changes++;
        vm.Update();
        Assert.Equal(0, changes);
        p.Lighting.Mode = LightMode.Fire;
        vm.Update();
        Assert.Equal(1, changes);
        await vm.Remove(vm.Games[1].Id);
        Assert.Equal((2, "", LightMode.Static), (vm.Games.Length, p.ActiveGame, p.Lighting.Mode));
        Assert.True(saved > 4);
    }

    [Theory]
    [InlineData(" Race 3 ", "Race 3")]
    [InlineData("Race 3 - Direct3D 12", "Race 3 - Direct3D 12")]
    [InlineData("What I am reading on this very long evening - Some Browser", "Some Browser")]
    [InlineData("What I am reading \u2014 on this very long evening \u2014 Some Browser", "Some Browser")]
    [InlineData("Averyveryveryveryveryveryveryverylongwordwithoutanyspace", "Averyveryveryveryveryveryveryverylongwor")]
    public void NameFromWindowTitle(string title, string name) =>
        Assert.Equal(name, GamesViewModel.CleanTitle(title));

    [Fact]
    public async Task ViewsInactiveProfile()
    {
        var p = new DeviceProfile();
        p.LeftStick.InnerDeadzone = 0.12;
        var vm = new GamesViewModel(p, id => { GameProfiles.Activate(p, id); return Task.CompletedTask; }, () => { });
        Assert.Equal(("", true), (vm.Selected, vm.All[0].IsOn));
        vm.Add("Race", "race.exe");

        var id = p.Games[0].Id;
        Assert.Equal((id, "race.exe", false), (vm.Selected, vm.All[1].State, vm.All[1].IsOn));

        await vm.Choose(id);
        p.Lighting.Mode = LightMode.Fire;
        p.Emulation.Gyro = GyroMode.Mouse;
        p.LeftStick.InnerDeadzone = 0.3;
        p.Runs = EmulationTarget.Xbox360;

        string State(int game, string title) => vm.All[game].Parts.First(x => x.Title == title).State;

        Assert.Equal(("lighting.Fire", "lighting.SolidColor"), (State(1, "tray.Light"), State(0, "tray.Light")));
        Assert.Equal(("Xbox 360", "DualSense"), (State(1, "tray.GamesSee"), State(0, "tray.GamesSee")));
        Assert.Equal(
            ("emulation.Mouse", "common.Off"), (State(1, "emulation.Gyroscope"), State(0, "emulation.Gyroscope")));
        Assert.Contains("30%", State(1, "games.StickResponse"));
        Assert.Contains("12%", State(0, "games.StickResponse"));
        Assert.Null(vm.All[1].Parts[0].Color);
        Assert.NotNull(vm.All[0].Parts[0].Color);

        vm.Selected = "";
        await vm.Choose("");
        Assert.Equal(("", "lighting.Fire"), (vm.Selected, State(1, "tray.Light")));
        vm.Selected = id;
        await vm.Remove(id);
        Assert.Equal(("", 1), (vm.Selected, vm.All.Length));
    }

    [Fact]
    public void NotifiesOnce()
    {
        var notices = new Notices();

        PadNow Pad(string profile, string sees, bool emulates) =>
            new("a", "Pad", true, true, 80, ChargingState.Discharging, 15, sees, emulates, "", false, false, profile);

        for (var t = 0.0; t < 3; t += 0.5)
        {
            notices.Step(t, [Pad("", "DualSense", false)]);
        }

        var told = new List<Notice>();
        for (var t = 3.0; t < 8; t += 0.5)
        {
            told.AddRange(notices.Step(t, [Pad("Race", t < 3.5 ? "DualSense" : "Xbox 360", t >= 3.5)]));
        }

        var one = Assert.Single(told);
        Assert.Contains("Race", one.Title);
        Assert.Contains("Xbox 360", one.More);
    }

    [Fact]
    public void ExplainsIdleDisconnect()
    {
        var notices = new Notices();

        PadNow Pad(bool idle) =>
            new("a", "Pad", true, true, 80, ChargingState.Discharging, 15, "DualSense", false, "", false, idle);

        for (var t = 0.0; t < 3; t += 0.5)
        {
            notices.Step(t, [Pad(t > 2)]);
        }

        var told = new List<Notice>();
        for (var t = 3.0; t < 8; t += 0.5)
        {
            told.AddRange(notices.Step(t, []));
        }

        Assert.Equal(Loc.T("notice.SwitchedOff"), Assert.Single(told).Title);
    }

    [Fact]
    public void OneShortcutPerButton()
    {
        var s = new ShortcutSettings
        {
            Items =
            [
                new() { Button = SourceButton.Cross, Action = PadAction.Mute },
                new() { Button = SourceButton.L2Digital, Action = PadAction.TurnOff }
            ]
        };
        s.Normalize();
        Assert.Equal(ShortcutSettings.Standard().Select(i => i.Button), s.Items.Select(i => i.Button));
        var vm = new ShortcutsViewModel(s, () => { });
        var cross = vm.Rows.First(r => r.Name == "✕");

        Assert.Equal(PadAction.Mute, cross.Action.Value);
        vm.Restore.Execute(null);
        Assert.Equal(PadAction.PlayPause, cross.Action.Value);
        Assert.Equal(Enum.GetValues<PadAction>().Order(), ShortcutsViewModel.Actions.Select(a => a.Item1).Order());
    }

    [Fact]
    public void HandlesUnknownProgram()
    {
        Assert.Equal("", default(FrontProgram).Name);
        Assert.Null(GameProfiles.For([new GameProfile { Programs = ["game.exe"] }], default(FrontProgram).Name));
    }
}
