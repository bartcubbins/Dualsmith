// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;
using Dualsmith.Pad3D;
using Xunit;

namespace Dualsmith.Tests;

public class BodyColorTests
{
    [Fact]
    public void ReadsColorFromSerial()
    {
        Assert.Equal("Starlight Blue", BodyColor.Find(BodyColor.GetCode("A12305xxx00000000"))?.Name);
        Assert.Equal("ZB", BodyColor.GetCode("A123zb00000000000"));
        Assert.Null(BodyColor.GetCode(""));
        Assert.Null(BodyColor.GetCode("ac:36:1b:9a"));
        Assert.Null(BodyColor.Find("99"));
    }

    [Fact]
    public void ColorsHaveSkins()
    {
        Assert.All(BodyColor.All, c => Assert.Contains(PadSkin.All, s => s.Id == c.Skin));
        Assert.Equal(BodyColor.All.Length, BodyColor.All.Select(c => c.Code).Distinct().Count());
    }

    [Fact]
    public void AnniversarySkinHasColoredSymbols()
    {
        var skin = PadSkin.Find(BodyColor.Find("30")!.Skin);
        Assert.True(skin.IsRetro);
        Assert.Equal(0, PadPose.Ink(skin).W);
        Assert.Equal(1, PadPose.Ink(PadSkin.Find("white")).W);
    }

    /// <summary>Used in simple mode and for notifications, created by tools/PadPictures.</summary>
    [Fact]
    public void ShippedSkinsHavePictures()
    {
        var folder = Repository.At("src", "Dualsmith.Core", "Assets", "Pad");
        Assert.All(PadStills.Shipped, s => Assert.True(File.Exists(Path.Combine(folder, s + ".png")), s));
        Assert.All(PadStills.Shipped, s => Assert.True(File.Exists(Path.Combine(folder, $"notice-{s}.png")), s));
    }
}
