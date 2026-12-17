// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;

namespace Dualsmith.Platform;

/// <summary>Detects the hid-playstation patch required for the microphone over Bluetooth, see EventGrab.cs.</summary>
internal static class KernelPatch
{
    private static readonly Uri Link = new(
        "https://lore.kernel.org/all/SY8PR01MB9299DCC08E94B1569D076B62D1432@SY8PR01MB9299.ausprd01.prod.outlook.com/");

    // The first kernel version with the fix. Null: not merged yet.
    private static readonly Version? Since = null;

    public static bool IsHere { get; } = IsIn(Environment.OSVersion.Version, Since);

    public static MicrophoneProblem? Problem => IsHere ? null : new(GetText(Since), Since == null ? Link : null);

    internal static bool IsIn(Version kernel, Version? since) => since != null && kernel >= since;

    internal static string GetText(Version? since)
    {
        var fix = since == null ? Loc.T("sound.FixIsOnItsWay") : Loc.F("sound.FixIsInLinux", since);
        return $"{Loc.T("sound.BugOfTheLinuxDriver")}\n{fix}";
    }
}
