// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public class UpdatesTests
{
    private readonly AppSettings _settings = new();
    private readonly List<string> _told = [];
    private DateTime _now = new(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    private int _asked, _saved;
    private Func<AppRelease[]> _published = () => [new(new(1, 1, 0), "- Snow")];

    private Updates Create()
    {
        var updates = new Updates(_settings, () => _saved++, new(1, 0, 0), () =>
        {
            _asked++;
            return Task.FromResult(_published());
        }, () => _now);
        updates.Found += v => _told.Add(v.ToString());
        return updates;
    }

    [Theory]
    [InlineData("v1.2.3", "1.2.3")]
    [InlineData("1.2", "1.2.0")]
    [InlineData("V2.0.0-beta+5", "2.0.0")]
    public void ReadsTheVersion(string tag, string version)
    {
        var release = Assert.Single(AppRelease.In($$"""[{ "tag_name": "{{tag}}", "assets": [] }]""", "Windows"));
        Assert.Equal(version, release.Version.ToString());
    }

    [Fact]
    public void SortsAndFiltersReleases()
    {
        var releases = AppRelease.In(
            """
            [
                { "tag_name": "v1.9.0" },
                { "tag_name": "v1.10.0" },
                { "tag_name": "v2.0.0", "prerelease": true },
                { "tag_name": "nightly" },
                {}
            ]
            """,
            "Windows");
        Assert.Equal(["1.10.0", "1.9.0"], releases.Select(r => r.Version.ToString()));
        Assert.Throws<System.Text.Json.JsonException>(() => AppRelease.In("{}", "Windows"));
    }

    [Fact]
    public void StripsMarkdown()
    {
        var release = Assert.Single(AppRelease.In(
            """
            [{
                "tag_name": "v1.0.0",
                "body": "## New\r\n* **Snow** on the `home` page, see [the guide](https://example.com)\r\n  It falls slowly.\r\n- 2 * 2\r\n"
            }]
            """,
            "Windows"));
        Assert.Equal("New\n- Snow on the home page, see the guide\n  It falls slowly.\n- 2 * 2", release.Notes);
    }

    [Theory]
    [InlineData("Only for: Linux", "Linux")]
    [InlineData("- Snow\r\n\r\n**Only for:** linux, Android", "Linux Android")]
    [InlineData("Only for: Linus", "Windows Linux Android")]         // a typo
    [InlineData("- Snow, only for: Linux", "Windows Linux Android")] // not on a separate line
    [InlineData("", "Windows Linux Android")]
    public void ReleaseForSomePlatforms(string notes, string systems)
    {
        var answer = $$"""[{ "tag_name": "v1.0.1", "body": {{System.Text.Json.JsonSerializer.Serialize(notes)}} }]""";
        string[] all = ["Windows", "Linux", "Android"];
        Assert.Equal(systems.Split(' '), all.Where(s => AppRelease.In(answer, s).Length == 1));
    }

    [Fact]
    public void HidesPlatformLine()
    {
        var release = Assert.Single(
            AppRelease.In("""[{ "tag_name": "v1.0.1", "body": "- Snow\n\nOnly for: Linux" }]""", "Linux"));
        Assert.Equal("- Snow", release.Notes);
    }

    [Fact]
    public void HidesListOfFiles()
    {
        var release = Assert.Single(AppRelease.In(
            """[{ "tag_name": "v1.0.1", "body": "### New\n- Snow\n\n### Download\n- **Windows**: `a.exe`\n- **Linux**: `a.deb`\n" }]""",
            "Windows"));
        Assert.Equal("New\n- Snow", release.Notes);
    }

    [Fact]
    public async Task ShowsNotesOfAllNewVersions()
    {
        _published = () =>
        [
            new(new(1, 2, 0), "- Rain"), new(new(1, 1, 0), "- Snow"), new(new(1, 0, 0), "- Sun"), new(new(0, 9, 0), "-")
        ];
        var updates = Create();
        Assert.Empty(updates.Changes);
        await updates.FetchReleases();
        Assert.Equal(["- Rain", "- Snow"], updates.Changes.Select(r => r.Notes));

        // After updating, show the changes of the installed version.
        _published = () => [new(new(1, 0, 0), "- Sun"), new(new(0, 9, 0), "-")];
        await updates.FetchReleases();
        Assert.Equal(["- Sun"], updates.Changes.Select(r => r.Notes));
    }

    [Theory]
    [InlineData(UpdateInterval.Daily, 1)]
    [InlineData(UpdateInterval.Weekly, 7)]
    [InlineData(UpdateInterval.Monthly, 30)]
    public void UsesSelectedInterval(UpdateInterval rhythm, int days)
    {
        // Never checked.
        Assert.True(rhythm.IsDue(default, _now));
        Assert.False(rhythm.IsDue(_now, _now.AddDays(days).AddMinutes(-1)));
        Assert.True(rhythm.IsDue(_now, _now.AddDays(days)));
        Assert.False(UpdateInterval.Never.IsDue(default, _now));
    }

    [Fact]
    public void PhoneDownloadMatchesVersion()
    {
        var version = Updates.Current;
        Assert.EndsWith(
            $"/releases/download/v{version}/Dualsmith-{version}.apk", Homepage.PhoneApp.AbsoluteUri);
    }

    [Fact]
    public async Task ChecksDailyAndNotifiesOnce()
    {
        var updates = Create();
        await updates.CheckIfDue();
        await updates.CheckIfDue();
        Assert.Equal((1, 1, UpdateState.Newer, new Version(1, 1, 0)), (_asked, _saved, updates.State, updates.Newer));
        _now += TimeSpan.FromHours(25);
        await updates.CheckIfDue();
        _published = () => [new(new(1, 2, 0), "")];
        _now += TimeSpan.FromHours(25);
        await updates.CheckIfDue();
        Assert.Equal(["1.1.0", "1.2.0"], _told);

        // Preserved after a restart, without checking again.
        Assert.Equal((UpdateState.Newer, new Version(1, 2, 0)), (Create().State, Create().Newer));
        Assert.Equal(3, _asked);
    }

    [Fact]
    public async Task ViewModelUpdatesWhileOpen()
    {
        var updates = Create();
        var page = new UpdatesViewModel(updates, new UpdateInstall(null, ""), work => work());
        var changes = 0;
        page.PropertyChanged += (_, _) => changes++;
        Assert.Equal((true, false, ""), (page.CanCheck, page.HasNewer, page.NewerIs));

        page.Follow();
        await updates.FetchReleases();
        // Opened, checking, result.
        Assert.Equal((3, true), (changes, page.HasNewer));
        Assert.Contains("1.1.0", page.State);

        page.Detach();
        await updates.FetchReleases();
        Assert.Equal(3, changes);
    }

    [Fact]
    public async Task IgnoresSameVersion()
    {
        foreach (var releases in new AppRelease[][] { [], [new(new(1, 0, 0), "")], [new(new(0, 9, 9), "")] })
        {
            _published = () => releases;
            var updates = Create();
            await updates.FetchReleases();
            Assert.Equal((UpdateState.Newest, (Version?)null), (updates.State, updates.Newer));
        }

        Assert.Empty(_told);
    }

    [Fact]
    public async Task RetriesOfflineAndRespectsSetting()
    {
        _published = () => throw new HttpRequestException();
        var updates = Create();
        await updates.CheckIfDue();
        await updates.CheckIfDue();
        Assert.Equal((2, UpdateState.Failed), (_asked, updates.State));
        _settings.UpdatesEvery = UpdateInterval.Never;
        await updates.CheckIfDue();
        Assert.Equal(2, _asked);
        // The button still works.
        await updates.FetchReleases();
        Assert.Equal(3, _asked);
    }

    [Fact]
    public async Task HandlesClockChange()
    {
        _settings.UpdatesLookedAt = _now.AddYears(3);
        await Create().CheckIfDue();
        Assert.Equal(1, _asked);
    }
}
