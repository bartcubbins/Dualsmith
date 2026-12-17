// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core;

/// <summary>Notification sounds.</summary>
public static class NoticeSounds
{
    public static string GetFile(Notice n) =>
        Path.Combine(AppContext.BaseDirectory, "Assets", "Sounds", GetName(n) + ".wav");

    internal static string GetName(Notice n) => (n.Kind, n.Light) switch
    {
        (NoticeKind.Connection, NoticeLight.Off) => "disconnected",
        (NoticeKind.Connection, _) => "connected",
        (NoticeKind.Battery, NoticeLight.Green) => "charged",
        (NoticeKind.Battery, _) => "low",
        _ => "news",
    };
}
