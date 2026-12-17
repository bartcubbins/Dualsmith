// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core;

public static class DeviceNames
{
    /// <summary>
    /// A single controller is shown by name only. Several get their colour, and a number if they still look the same.
    /// </summary>
    public static List<string> GetNames(IReadOnlyList<(string Name, string? Color)> devices)
    {
        if (devices.Count < 2) return devices.Select(d => d.Name).ToList();

        var names = devices.Select(d => d.Color == null ? d.Name : $"{d.Name}, {d.Color}").ToList();
        return names.Select((n, i) => names.Count(o => o == n) == 1
            ? n
            : $"{n} #{names.Take(i + 1).Count(o => o == n)}").ToList();
    }
}
