// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;

namespace Dualsmith.Platform;

/// <summary>
/// Notification settings of KDE Plasma. Plasma enables "Do Not Disturb" automatically for fullscreen apps and while the
/// screen is captured, which this app does for the lighting. Its notification service does not expose the reason, so
/// the settings are read directly.
/// </summary>
internal static class PlasmaNotices
{
    private const string
        Quiet = "[DoNotDisturb]", Until = "Until", WhenFullScreen = "WhenFullscreen",
        Popups = "[Notifications]", Timeout = "PopupTimeout";

    private const int DatePartCount = 6;

    private static string File =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "plasmanotifyrc");

    /// <summary>Whether the user enabled "Do Not Disturb", as opposed to a fullscreen app.</summary>
    public static bool IsQuietWanted() => IsQuietWanted(Read(), DateTime.Now);

    /// <summary>Display time of notifications, null if set to the default.</summary>
    public static double? Seconds() => Seconds(Read());

    // Empty if the setting does not exist.
    private static string[] Read()
    {
        try
        {
            return System.IO.File.ReadAllLines(File);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static ILookup<string, string> ValuesIn(IEnumerable<string> settings, string group) => settings
        .SkipWhile(line => line.Trim() != group).Skip(1)
        .TakeWhile(line => !line.StartsWith('['))
        .Select(line => line.Split('=', 2))
        .Where(parts => parts.Length == 2)
        .ToLookup(parts => parts[0].Trim(), parts => parts[1].Trim());

    /// <param name="settings">Lines of plasmanotifyrc.</param>
    internal static double? Seconds(IEnumerable<string> settings) =>
        int.TryParse(ValuesIn(settings, Popups)[Timeout].LastOrDefault(), out var milliseconds) && milliseconds > 0
            ? milliseconds / 1000.0
            : null;

    /// <param name="settings">Lines of plasmanotifyrc.</param>
    /// <param name="now">The local time.</param>
    internal static bool IsQuietWanted(IEnumerable<string> settings, DateTime now)
    {
        var values = ValuesIn(settings, Quiet);

        // If the automatic mode for fullscreen apps is disabled, there must be another reason.
        return values[WhenFullScreen].LastOrDefault() == "false"
            || values[Until].LastOrDefault() is { } until && GetTime(until) > now;
    }

    // For example "2026,12,26,16,5,0.25", followed by the time zone if it is not the local one.
    private static DateTime? GetTime(string text)
    {
        var parts = text.Split(',');
        if (parts.Length < DatePartCount) return null;

        var numbers = new double[DatePartCount];
        for (var i = 0; i < DatePartCount; i++)
        {
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[i]))
            {
                return null;
            }
        }

        try
        {
            var day = new DateTime((int)numbers[0], (int)numbers[1], (int)numbers[2]);
            var time = day.AddHours(numbers[3]).AddMinutes(numbers[4]).AddSeconds(numbers[5]);

            var hasZone = parts.Length > DatePartCount;
            return hasZone && TimeZoneInfo.TryFindSystemTimeZoneById(parts[^1].Trim(), out var zone)
                ? TimeZoneInfo.ConvertTime(time, zone, TimeZoneInfo.Local)
                : time;
        }
        catch (ArgumentException)
        {
            // Invalid date.
            return null;
        }
    }
}
