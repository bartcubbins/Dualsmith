// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.Settings;

/// <summary>Interval of the automatic update check.</summary>
public enum UpdateInterval { Daily, Weekly, Monthly, Never }

/// <summary>Decides when the next update check is due.</summary>
public static class UpdateIntervals
{
    /// <summary>Whether the next check is due.</summary>
    /// <param name="last">Time of the last check.</param>
    public static bool IsDue(this UpdateInterval interval, DateTime last, DateTime now)
    {
        int? days = interval switch
        {
            UpdateInterval.Daily => 1,
            UpdateInterval.Weekly => 7,
            UpdateInterval.Monthly => 30,
            _ => null
        };

        // Handles a clock that was set back.
        return days != null && (now < last || (now - last).TotalDays >= days);
    }
}
