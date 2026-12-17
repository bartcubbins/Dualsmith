// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json;
using System.Text.RegularExpressions;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core;

/// <summary>Project links.</summary>
public static partial class Homepage
{
    // "owner/name" on GitHub. Update checks are disabled if empty.
    private const string Published = "bartcubbins/Dualsmith";

    /// <summary>Can be overridden for tests together with the data folder.</summary>
    public static string Repository { get; } =
        SettingsStore.CustomFolder != null
            && Environment.GetEnvironmentVariable("DUALSMITH_REPOSITORY") is { } other
            && Name().IsMatch(other)
            ? other
            : Published;

    public static bool IsKnown => Repository != "";
    public static Uri Download => new($"https://github.com/{Repository}/releases/latest");

    /// <summary>Download link of a release file.</summary>
    public static Uri GetFile(Version version, string name) =>
        new($"https://github.com/{Repository}/releases/download/v{version}/{name}");

    /// <summary>File name of the Android app.</summary>
    public static string PhoneFile(Version version) => $"Dualsmith-{version}.apk";

    /// <summary>Android app of the same release, which is compatible with this version.</summary>
    public static Uri PhoneApp => GetFile(Updates.Current, PhoneFile(Updates.Current));

    public static Uri Problems => new($"https://github.com/{Repository}/issues/new");

    [GeneratedRegex(@"^[\w-]+/[\w.-]+$")]
    private static partial Regex Name();

    /// <summary>
    /// Gets the latest releases for this platform, newest first. For store versions, the store decides which of them
    /// are available. No data about the user or the controller is sent.
    /// </summary>
    public static Task<AppRelease[]> Releases()
    {
        var platform = AppPlatform.Current;
        return platform.Store is { } store
            ? StoreReleases.Query(store, Updates.Current, () => Releases(platform.Read))
            : Releases(platform.Read);
    }

    /// <inheritdoc cref="Releases()"/>
    /// <param name="read">See <see cref="IPlatform.Read"/>.</param>
    public static async Task<AppRelease[]> Releases(Func<Uri, Task<string?>> read) =>
        await read(new($"https://api.github.com/repos/{Repository}/releases")) is { } answer
            ? AppRelease.In(answer, AppRelease.ThisSystem)
            : [];

    /// <summary>Tag of the latest release of a repository, or null.</summary>
    internal static async Task<string?> NewestTag(string repository)
    {
        var answer = await AppPlatform.Current.Read(new($"https://api.github.com/repos/{repository}/releases/latest"));
        return answer == null ? null : JsonSerializer.Deserialize(answer, AppJson.Default.PublishedRelease)?.Tag;
    }

    /// <summary>Normalised to three numbers, otherwise 1.2 would be older than 1.2.0.</summary>
    internal static Version? Parse(string text) =>
        Version.TryParse(text, out var v) ? new(v.Major, v.Minor, Math.Max(0, v.Build)) : null;
}

public enum UpdateState { NotAsked, Asking, Newest, Newer, Failed }

/// <summary>Checks for new versions periodically. Installation is handled by <see cref="UpdateInstall"/>.</summary>
/// <param name="ask">Returns the published versions, newest first.</param>
/// <param name="now">Current time in UTC.</param>
public sealed class Updates(
    IUpdateMemory settings, Action save, Version current, Func<Task<AppRelease[]>> ask, Func<DateTime> now)
    : IDisposable
{
    private static readonly TimeSpan
        FirstAfter = TimeSpan.FromMinutes(1),
        LooksEvery = TimeSpan.FromHours(1);

    private readonly SemaphoreSlim _one = new(1, 1);
    private Timer? _timer;

    public UpdateState State { get; private set; } =
        settings.Releases.Any(r => r.Version > current) ? UpdateState.Newer
            : settings.UpdatesLookedAt != default ? UpdateState.Newest
            : UpdateState.NotAsked;

    /// <summary>Newer version, if known, including from a previous run.</summary>
    public Version? Newer => settings.Releases.FirstOrDefault(r => r.Version > current)?.Version;

    /// <summary>Changes since this version, newest first. If there are none, the changes of this version.</summary>
    public IReadOnlyList<AppRelease> Changes =>
    [
        .. settings.Releases.Where(r => (Newer == null ? r.Version == current : r.Version > current) && r.Notes != "")
    ];

    /// <summary>Raised on a background thread.</summary>
    public event Action? Changed;

    /// <summary>
    /// A version the user has not been told about yet. Raised once per version on a background thread.
    /// </summary>
    public event Action<Version>? Found;

    public static Version Current { get; } = Homepage.Parse(
        typeof(Updates).Assembly.GetName().Version?.ToString() ?? "")
        ?? new(0, 0, 0);

    public void Start() => _timer = new Timer(_ => _ = CheckIfDue(), null, FirstAfter, LooksEvery);

    /// <summary>Automatic check at the interval chosen by the user.</summary>
    public async Task CheckIfDue()
    {
        if (settings.UpdatesEvery.IsDue(settings.UpdatesLookedAt, now()))
        {
            await FetchReleases();
        }
    }

    /// <summary>Checks now. Never throws.</summary>
    public async Task FetchReleases()
    {
        if (!await _one.WaitAsync(0)) return;

        try
        {
            Set(UpdateState.Asking);
            var releases = await ask();
            // Skip versions that are older than the installed one.
            settings.Releases = [.. releases.Where(r => r.Version >= current)];
            settings.UpdatesLookedAt = now();
            Set(Newer == null ? UpdateState.Newest : UpdateState.Newer);

            if (Newer is { } version && settings.ToldVersion != version.ToString())
            {
                settings.ToldVersion = version.ToString();
                Journal.Note($"Version {version} can be downloaded");
                Found?.Invoke(version);
            }

            save();
        }
        catch (Exception ex)
        {
            // Usually there is no internet connection. Retry in an hour.
            System.Diagnostics.Debug.WriteLine($"Updates: {ex.Message}");
            Set(UpdateState.Failed);
        }
        finally
        {
            _one.Release();
        }
    }

    private void Set(UpdateState state)
    {
        State = state;
        Changed?.Invoke();
    }

    public void Dispose() => _timer?.Dispose();
}
