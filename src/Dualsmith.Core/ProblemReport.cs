// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Dualsmith.Core;

/// <summary>
/// Creates a problem report with versions, controllers and the last events and errors. Always in English. The user
/// reviews and sends it, the app never does.
/// </summary>
public static partial class ProblemReport
{
    /// <summary>Also queries the drivers, which takes a moment.</summary>
    public static string Collect()
    {
        var s = AppServices.Settings.Settings;

        List<string> lines =
        [
            $"Dualsmith {Updates.Current}",
            $"{RuntimeInformation.OSDescription.Trim()}, {RuntimeInformation.OSArchitecture}, "
                + $"app {RuntimeInformation.ProcessArchitecture}",
            $"Language {s.Language} ({CultureInfo.InstalledUICulture.Name}), theme {s.Theme}, "
                + $"simple mode {(s.SimpleMode ? "on" : "off")}",
            "Drivers: "
                + string.Join(", ", AppPlatform.Current.Drivers.Select(d => $"{d.Name} {(d.IsThere ? "yes" : "no")}")),
            $"Phone {(s.Remote.Enabled ? "on" : "off")}, overlay {(s.Overlay.Enabled ? "on" : "off")}",
        ];
        if (AppServices.Devices.Problem is { } problem)
        {
            lines.Add($"Problem: {problem}");
        }

        var devices = AppServices.Devices.Devices;
        if (devices.Count == 0)
        {
            lines.Add("No controller is connected");
        }

        foreach (var d in devices)
        {
            var state = d.State;
            var stats = d.Stats;
            var ctx = AppServices.GetContext(d);
            lines.Add("");
            lines.Add($"{d.DisplayName}{(d.IsDemo ? ", made up for testing" : "")}");

            if (d.Firmware is { } f)
            {
                lines.Add(
                    $"  update {f.UpdateVersionText}, board {f.Board}"
                    + $", hardware {f.HardwareInfo:X8}, built {f.BuildDate}");
            }

            lines.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"  {stats.RateHz:0} reports a second"
                + $", interval {stats.IntervalMinMs:0.0} / {stats.IntervalAvgMs:0.0} / {stats.IntervalMaxMs:0.0} ms"
                + $", lost {stats.DroppedSeq}, damaged {stats.CrcErrors}, all {stats.TotalReports}"));
            lines.Add(state.IsFullReport
                ? $"  battery {state.BatteryPercent}%, {state.Charging}"
                : "  battery unknown");
            if (ctx == null) continue;

            var p = ctx.Profile;
            var e = ctx.Profile.Emulation;
            lines.Add(
                $"  emulation {ctx.Seen}{(ctx.EmulationError == "" ? "" : $", problem: {ctx.EmulationError}")}"
                + $", real one hidden: {(e.HideRealController ? "yes" : "no")}"
                + $", gyroscope {e.Gyro}, touchpad {e.Touchpad}");
            lines.Add(
                $"  light {p.Lighting.Mode}, touchpad as a mouse {(p.Trackpad.Enabled ? "on" : "off")}"
                + $", profiles {p.Games.Count}, one is on: {(p.ActiveGame == "" ? "no" : "yes")}");
        }

        return Create(
            lines,
            Journal.ReadTail(),
            ErrorLog.ReadTail(),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.UserName,
            Environment.MachineName);
    }

    /// <param name="home">
    /// User folder. It is removed from the report, like the names of the user and the computer, because they appear in
    /// paths.
    /// </param>
    public static string Create(
        IEnumerable<string> lines, string events, string log, string home, string user, string computer)
    {
        var text = new StringBuilder();
        foreach (var line in lines)
        {
            text.AppendLine(line);
        }

        if (events != "")
        {
            text.AppendLine().AppendLine("Last events:").AppendLine(events.Trim());
        }

        text.AppendLine().AppendLine(log == "" ? "No errors were written down." : "Last errors:").Append(log.Trim());
        return RemovePersonalData(text.ToString(), home, user, computer).Trim();
    }

    /// <summary>Removes personal data: controller addresses, device paths, user and computer names.</summary>
    public static string RemovePersonalData(string text, string home, string user, string computer)
    {
        text = DevicePath().Replace(text, "<device>");
        text = Address().Replace(text, "<address>");
        text = HomeNetwork().Replace(text, "<network address>");

        if (home.Length > 3)
        {
            text = text.Replace(home, "<home>", StringComparison.OrdinalIgnoreCase);
        }

        foreach (var name in new[] { user, computer })
        {
            // Match whole words only, otherwise a user name like "Al" would remove letters everywhere.
            if (name.Length > 1)
            {
                text = Regex.Replace(
                    text,
                    $@"(?<!\w){Regex.Escape(name)}(?!\w)",
                    "<name>",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            }
        }

        return text;
    }

    /// <summary>With colons, with dashes or as Windows writes it into the serial number.</summary>
    [GeneratedRegex(
        @"(?<![0-9A-Fa-f])[0-9A-Fa-f]{2}([:-][0-9A-Fa-f]{2}){5}(?![0-9A-Fa-f])"
        + @"|(?<![0-9A-Za-z])[0-9A-Fa-f]{12}(?![0-9A-Za-z])")]
    private static partial Regex Address();

    [GeneratedRegex(@"(\\\\[?.]\\|\b(HID|USB|BTHENUM|BTHLEDEVICE)\\)[^\s'"",]+", RegexOptions.IgnoreCase)]
    private static partial Regex DevicePath();

    [GeneratedRegex(@"\b(192\.168|10\.\d{1,3}|172\.(1[6-9]|2\d|3[01]))\.\d{1,3}\.\d{1,3}\b")]
    private static partial Regex HomeNetwork();
}
