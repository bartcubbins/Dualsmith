// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.RegularExpressions;
using Dualsmith.Core.Settings;

namespace Dualsmith.Platform;

public enum DriverAge
{
    /// <summary>Not installed, or the version could not be read.</summary>
    Unknown,

    /// <summary>The version the app was tested with.</summary>
    Tested,

    /// <summary>Older than the tested version, which the app can install.</summary>
    Older,

    /// <summary>Newer than the tested version, installed by the user.</summary>
    Untested,

    /// <summary>The tested version is installed and a newer release is available.</summary>
    CanBeNewer
}

/// <summary>
/// Compares installed drivers with the tested versions in <see cref="DriverPackage"/> and with the latest releases.
/// Newer releases are only reported, never downloaded.
/// </summary>
/// <param name="ask">Returns the latest version of a GitHub repository, null if there is none.</param>
/// <param name="now">Current time in UTC.</param>
public sealed partial class DriverVersions(
    AppSettings settings, Action save, Func<string, Task<Version?>> ask, Func<DateTime> now)
{
    private readonly SemaphoreSlim _one = new(1, 1);

    /// <summary>Raised on a background thread.</summary>
    public event Action? Changed;

    /// <summary>Checks at the interval configured for app updates. Never throws.</summary>
    public async Task CheckIfDue()
    {
        if (!settings.UpdatesEvery.IsDue(settings.DriversLookedAt, now())) return;

        if (!await _one.WaitAsync(0)) return;

        try
        {
            var found = new Dictionary<string, string>();
            foreach (var package in DriverPackage.All)
            {
                if (package.Repository != null && await ask(package.Repository) is { } newest)
                {
                    found[package.Name] = newest.ToString();
                }
            }

            // Assign them together, because another thread may be saving the settings.
            settings.NewestDrivers = found;
            settings.DriversLookedAt = now();
            save();
            Changed?.Invoke();
        }
        catch (Exception ex)
        {
            // Usually there is no internet connection. Retry when the page is opened again.
            System.Diagnostics.Debug.WriteLine($"Drivers: {ex.Message}");
        }
        finally
        {
            _one.Release();
        }
    }

    public Version? GetNewest(DriverPackage package) =>
        settings.NewestDrivers.TryGetValue(package.Name, out var text) ? Parse(text) : null;

    public DriverAge GetAge(DriverPackage package, Version? installed)
    {
        if (installed == null || Parse(package.Version) is not { } tested) return DriverAge.Unknown;
        if (installed < tested) return DriverAge.Older;
        if (installed > tested) return DriverAge.Untested;

        return GetNewest(package) > tested ? DriverAge.CanBeNewer : DriverAge.Tested;
    }

    /// <summary>Version from the list of installed programs.</summary>
    public static Version? Installed(DriverPackage package, IEnumerable<DriverRemoval.Entry> programs) => programs
        .Where(p => p.Publisher.Contains(package.Publisher, StringComparison.OrdinalIgnoreCase)
            && p.Name.Contains(package.Product, StringComparison.OrdinalIgnoreCase))
        .Select(p => Parse(p.Version))
        .FirstOrDefault(v => v != null);

    /// <summary>
    /// Parses "v.0.9.8.1", "1.5.230" and similar. Always returns four components, otherwise 1.5.230 would compare as
    /// older than 1.5.230.0.
    /// </summary>
    public static Version? Parse(string text)
    {
        if (!Version.TryParse(Numbers().Match(text).Value, out var v)) return null;
        return new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
    }

    [GeneratedRegex(@"\d+(\.\d+){1,3}")]
    private static partial Regex Numbers();
}
