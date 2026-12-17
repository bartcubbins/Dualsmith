// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core;

/// <summary>A store that installed the app and delivers its updates.</summary>
public interface IAppStore
{
    /// <summary>Newer version available in the store, or null.</summary>
    Task<Version?> FindUpdate();

    /// <summary>Downloads and installs the update. The app is closed and restarted by it.</summary>
    /// <returns>As with <see cref="IUpdateSetup.Install"/>.</returns>
    Task<string> Install();

    /// <summary>Store page for updating manually.</summary>
    Uri Page { get; }
}

/// <summary>Combines the version offered by the store with the release notes from GitHub.</summary>
public static class StoreReleases
{
    /// <param name="published">
    /// GitHub releases, newest first. A version often reaches the store later and is not offered before that.
    /// </param>
    public static async Task<AppRelease[]> Query(
        IAppStore store, Version current, Func<Task<AppRelease[]>> published)
    {
        var offer = await store.FindUpdate();
        AppRelease[] releases = [];
        try
        {
            releases = await published();
        }
        catch (Exception ex)
        {
            // The version itself is still known.
            Journal.Note($"Nothing is known about what is new: {ex.Message}");
        }

        if (offer == null) return [.. releases.Where(r => r.Version <= current)];

        // Microsoft does not document whether this is the new or the installed version.
        var version = offer > current ? offer : releases.FirstOrDefault()?.Version;
        if (version == null || version <= current)
        {
            throw new InvalidOperationException("The Store has a new version, but its number is not known.");
        }

        return
        [
            releases.FirstOrDefault(r => r.Version == version) ?? new(version, ""),
            .. releases.Where(r => r.Version < version)
        ];
    }
}
