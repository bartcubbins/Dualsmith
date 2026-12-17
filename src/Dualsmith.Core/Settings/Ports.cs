// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using Dualsmith.Core.Remote;

namespace Dualsmith.Core.Settings;

/// <summary>Default ports.</summary>
public static class Ports
{
    public const int Phones = RemoteProtocol.Port, Overlay = 47621;

    // Lower ports are reserved for the system.
    private const int Min = 1024;

    /// <summary>Parses user input, null if it is not a valid port.</summary>
    public static int? Read(string text) =>
        int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var port)
        && port is >= Min and <= ushort.MaxValue
            ? port
            : null;
}
