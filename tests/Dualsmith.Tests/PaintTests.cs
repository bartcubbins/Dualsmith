// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json;
using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public class PaintTests
{
    private readonly AppSettings _settings = new() { PadSkin = "red" };
    // Null until a test connects one.
    private DeviceProfile? _pad;
    private int _saved;

    private PaintViewModel Create() =>
        new(_settings, () => _pad, () => _saved++, () => PadSkin.Find("blue"), new Random(7));

    [Fact]
    public void EditCreatesCustomSkin()
    {
        var vm = Create();
        Assert.False(vm.IsOwn);

        vm.Shell.Value = new Rgb(1, 2, 3);

        Assert.True(vm.IsOwn);
        Assert.Equal(0x010203, vm.Now.Shell);
        Assert.Equal(PadSkin.Find("red").Keys, vm.Now.Keys);
        Assert.Equal(0xA8123A, PadSkin.Find("red").Shell);
        Assert.Single(_settings.OwnSkins);
        Assert.Equal(_settings.OwnSkins[0].Id, _settings.PadSkin);
        Assert.True(_saved > 0);

        vm.Ink.Value = new Rgb(9, 9, 9);
        Assert.Single(_settings.OwnSkins);
        Assert.Equal((0x010203, 0x090909), (vm.Now.Shell, vm.Now.Ink));
    }

    [Fact]
    public void AutomaticStartsFromRealColor()
    {
        _settings.PadSkin = PadSkin.Auto;
        var vm = Create();
        Assert.Equal("blue", vm.Now.Id);

        vm.Finish.Value = PadFinish.Chrome;

        Assert.Equal(PadSkin.Find("blue").Shell, vm.Now.Shell);
        Assert.Equal(PadFinish.Chrome, vm.Now.Finish);
    }

    [Fact]
    public void TwoColorFinishAddsColor()
    {
        var vm = Create();
        vm.Finish.Value = PadFinish.Chameleon;

        Assert.True(vm.HasSecond);
        Assert.NotEqual(0, vm.Now.Second);
        Assert.NotEqual(vm.Now.Shell, vm.Now.Second);

        var second = vm.Now.Second;
        vm.Finish.Value = PadFinish.Fade;
        Assert.Equal(second, vm.Now.Second);
    }

    [Fact]
    public void SticksAreBlackByDefault()
    {
        var vm = Create();
        Assert.Equal(0, PadPose.Sticks(vm.Now).W);
        Assert.Equal(PadSkin.Black, vm.Sticks.Value.Number);

        vm.Sticks.Value = new Rgb(1, 2, 3);

        Assert.Equal(0x010203, vm.Now.Sticks);
        Assert.Equal(1, PadPose.Sticks(vm.Now).W);
    }

    [Fact]
    public void RandomKeepsUserSkins()
    {
        var vm = Create();
        vm.Shell.Value = new Rgb(1, 2, 3);
        var painted = vm.Now;

        vm.Shuffle();
        vm.Shuffle();
        Assert.Equal(2, _settings.OwnSkins.Count);
        Assert.Equal(painted, _settings.OwnSkins[0]);

        // Editing turns it into a custom skin.
        vm.Keys.Value = new Rgb(4, 5, 6);
        vm.Shuffle();
        Assert.Equal(3, _settings.OwnSkins.Count);
        Assert.Equal(3, _settings.OwnSkins.Select(s => s.Name).Distinct().Count());
    }

    [Fact]
    public void RandomSymbolsAreReadable()
    {
        var random = new Random(1);
        for (var i = 0; i < 300; i++)
        {
            var skin = PaintMixer.Mix(random);
            Assert.True(PadSkin.Rgb(skin.Ink).Length() - PadSkin.Rgb(skin.Keys).Length() > 0.6f, skin.ToString());
        }
    }

    [Fact]
    public void RandomCenterIsNotAlwaysBlack()
    {
        var random = new Random(1);
        var dark = Enumerable.Range(0, 300).Count(_ => PadSkin.Rgb(PaintMixer.Mix(random).Center).Length() < 0.3f);

        Assert.InRange(dark, 30, 150);
    }

    [Fact]
    public void RemovedSkinFallsBack()
    {
        var vm = Create();
        // Predefined skins cannot be deleted.
        vm.Remove();
        Assert.Equal("red", _settings.PadSkin);

        vm.IsRetro.Value = true;
        vm.Remove();

        Assert.Empty(_settings.OwnSkins);
        Assert.Equal(PadSkin.Auto, _settings.PadSkin);
    }

    [Fact]
    public void SkinPerController()
    {
        var (first, second) = (new DeviceProfile(), new DeviceProfile());
        _pad = first;
        var vm = Create();
        // The shared skin, as long as the controller has none of its own.
        Assert.Equal("red", vm.Now.Id);

        vm.Shell.Value = new Rgb(1, 2, 3);
        var made = vm.Now.Id;
        Assert.Equal((made, null, "red"), (first.Skin, second.Skin, _settings.PadSkin));

        _pad = second;
        vm.Poll();
        Assert.Equal("red", vm.Chosen.Value);

        // Custom colours are shared between both, and deleting one affects both.
        vm.Chosen.Value = made;
        Assert.True(vm.IsOwn);
        vm.Remove();
        _pad = first;
        vm.Poll();
        Assert.Equal((PadSkin.Auto, "blue"), (vm.Chosen.Value, vm.Now.Id));
    }

    [Fact]
    public void RejectsEmptyName()
    {
        var vm = Create();
        vm.Shell.Value = new Rgb(1, 2, 3);
        vm.Name.Value = "Skyline";
        vm.Name.Value = "  ";

        Assert.Equal("Skyline", vm.Now.Name);
    }

    [Fact]
    public void CustomSkinsRoundTrip()
    {
        var vm = Create();
        vm.Finish.Value = PadFinish.Chameleon;
        vm.Name.Value = "Skyline";

        var text = JsonSerializer.Serialize(_settings, AppJson.Default.AppSettings);
        var read = JsonSerializer.Deserialize(text, AppJson.Default.AppSettings)!;

        Assert.Equal(vm.Now, read.FindSkin(read.PadSkin));
        Assert.Equal("white", read.FindSkin("no such").Id);
        Assert.DoesNotContain("IsDark", text);
    }

    [Fact]
    public void PictureNameDependsOnSkin()
    {
        var red = PadSkin.Find("red");
        var own = red with { Id = "own-1" };

        Assert.Equal("red", PadStills.GetName(red));
        Assert.Equal(PadStills.GetName(own), PadStills.GetName(own with { Id = "own-2", Name = "Other" }));
        Assert.Equal(
            7,
            new[]
            {
                own, own with { Shell = 1 }, own with { Second = 1 }, own with { Finish = PadFinish.Chrome },
                own with { IsRetro = true }, own with { Ink = 1 }, own with { Sticks = 0 }
            }.Select(PadStills.GetName).Distinct().Count());
    }

    [Fact]
    public void UsesClosestPictureUntilDrawn()
    {
        Assert.Equal("red", PadStills.ClosestTo(PadSkin.Find("volcanic")));
        Assert.Equal("blue", PadStills.ClosestTo(PadSkin.Find("indigo")));
        Assert.Equal("white", PadStills.ClosestTo(PadSkin.Find("pearl")));
        Assert.Equal("anniversary", PadStills.ClosestTo(PadSkin.Find("white") with { Id = "own", IsRetro = true }));
        Assert.All(PadSkin.All, s => Assert.Contains(PadStills.ClosestTo(s), PadStills.Shipped));
    }

    [Fact]
    public void DeletesUnusedPictures()
    {
        var folder = Directory.CreateTempSubdirectory("stills-");
        try
        {
            var look = PadStills.GetName(PadSkin.Find("red") with { Id = "own-1" }).Split('-')[0];
            var saved = PadSkin.Find("red") with { Id = "own-2" };

            string[] names = [$"{look}-A", $"{look}-B", $"{look}-C", $"{look}-D", "0-Old", PadStills.GetName(saved)];
            foreach (var (name, age) in names.Select((n, i) => (n, i)))
            {
                foreach (var file in new[] { name, "notice-" + name })
                {
                    var path = Path.Combine(folder.FullName, file + ".png");
                    File.WriteAllText(path, "");
                    File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-age));
                }
            }

            // D is the oldest version of this skin, but it was displayed recently.
            Assert.Equal(
                [names[4], names[1], names[2]],
                    PadStills.DeleteUnused(folder.FullName, [saved], [names[3]], 2).Order());
            Assert.Equal(
                new[] { names[0], names[3], names[5] }.SelectMany(n => new[] { n + ".png", $"notice-{n}.png" }).Order(),
                folder.GetFiles().Select(f => f.Name).Order());
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
