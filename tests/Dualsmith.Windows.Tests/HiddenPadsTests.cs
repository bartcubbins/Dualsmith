// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Platform;
using Xunit;

namespace Dualsmith.Tests;

public sealed class HiddenPadsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;
    private readonly FakeHiding _driver = new();

    public void Dispose() => Directory.Delete(_folder, true);

    // Every call stands for another run of the app.
    private HiddenPads Open() => new(_driver, Path.Combine(_folder, "hidden.txt"));

    [Fact]
    public void RevealsAfterCrash()
    {
        _driver.Hidden.Add("hidden by the user");
        var crashed = Open();
        crashed.Hide("cable", out _);
        crashed.Hide("bluetooth", out _);
        crashed.Hide("cable", out _);

        Open().RevealAll();
        Assert.Equal(["hidden by the user"], _driver.Hidden);
    }

    [Fact]
    public void ForgetsUnhidden()
    {
        var pads = Open();
        pads.Hide("cable", out _);
        pads.Unhide("CABLE");

        // Now by the user.
        _driver.Hidden.Add("cable");
        Open().RevealAll();
        Assert.Equal(["cable"], _driver.Hidden);
    }

    [Fact]
    public void FailureIsNotRemembered()
    {
        _driver.Refused = "cable";
        Assert.False(Open().Hide("cable", out var error));
        Assert.Equal("refused", error);

        _driver.Hidden.Add("cable");
        Open().RevealAll();
        Assert.Equal(["cable"], _driver.Hidden);
    }

    [Fact]
    public void NothingToReveal() => Open().RevealAll();
}
