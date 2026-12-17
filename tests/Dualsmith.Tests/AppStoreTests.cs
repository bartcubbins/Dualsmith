// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

/// <summary>Updates through a store, with release notes from GitHub.</summary>
public class AppStoreTests : IAppStore
{
    private static readonly Version Current = new(1, 0, 0);
    private Version? _offer;
    private string _answer = "";
    private int _installed;

    private Func<AppRelease[]> _published = () =>
        [new(new(1, 2, 0), "- Later"), new(new(1, 1, 0), "- Snow"), new(Current, "- First")];

    Task<Version?> IAppStore.FindUpdate() => Task.FromResult(_offer);

    Task<string> IAppStore.Install()
    {
        _installed++;
        return Task.FromResult(_answer);
    }

    public Uri Page { get; } = new("shop://updates");

    private Task<AppRelease[]> Query() => StoreReleases.Query(this, Current, () => Task.FromResult(_published()));

    [Theory]
    [InlineData(null, "1.0.0")]                      // not in the store yet
    [InlineData("1.1.0", "1.1.0 1.0.0")]
    [InlineData("1.3.0", "1.3.0 1.2.0 1.1.0 1.0.0")] // not on GitHub yet
    [InlineData("1.0.0", "1.2.0 1.1.0 1.0.0")]       // the store reports the installed version
    public async Task ShowsOnlyStoreVersions(string? offer, string versions)
    {
        _offer = offer == null ? null : new(offer);
        Assert.Equal(versions, string.Join(' ', (await Query()).Select(r => r.Version)));
    }

    [Fact]
    public async Task WorksWithoutGitHub()
    {
        _published = () => throw new HttpRequestException("No internet");
        Assert.Empty(await Query());

        _offer = new(1, 1, 0);
        Assert.Equal(new AppRelease(_offer, ""), Assert.Single(await Query()));

        _offer = Current;
        await Assert.ThrowsAsync<InvalidOperationException>(Query);
    }

    [Fact]
    public async Task StoreInstallsUpdate()
    {
        _offer = new(1, 1, 0);
        var updates = new Updates(new AppSettings(), () => { }, Current, Query, () => DateTime.UtcNow);
        await updates.FetchReleases();
        var install = new UpdateInstall(null, "", this);
        var steps = new List<UpdateStep>();
        install.Changed += () => steps.Add(install.Step);
        var page = new UpdatesViewModel(updates, install, work => work());
        Assert.Equal((true, true, Page), (page.HasNewer, page.CanInstall, page.Page));
        Assert.Equal(Loc.T("settings.UpdatesNoteStore"), page.Note);

        await install.Install(_offer);
        // Cancelled by the user.
        Assert.Equal([UpdateStep.Installing, UpdateStep.Idle], steps);
        Assert.True(page.CanInstall);

        _answer = "refused";
        await install.Install(_offer);
        Assert.Equal((2, false, "refused"), (_installed, page.CanInstall, page.More));
        Assert.Equal(Loc.T("settings.OpenTheDownload"), page.Action);
    }
}
