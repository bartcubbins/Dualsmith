// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core;

/// <summary>
/// Detects other programs that may react to the PS button. Every program receives the press and there is no way to see
/// who handled it, so this only checks what is running.
/// </summary>
/// <param name="HasSteam">Steam is running and sees the physical controller.</param>
/// <param name="HasGameBar">Game Bar opens with the Guide button, and an Xbox controller is emulated.</param>
public readonly record struct PsButtonConflicts(bool HasSteam, bool HasGameBar)
{
    /// <summary>User-facing message, empty if there is no conflict.</summary>
    public string Message => (HasSteam, HasGameBar) switch
    {
        (true, true) => $"{Loc.T("shortcuts.SteamSeesPs")} {Loc.T("shortcuts.GameBarSeesPs")}",
        (true, false) => Loc.T("shortcuts.SteamSeesPs"),
        (false, true) => Loc.T("shortcuts.GameBarSeesPs"),
        _ => ""
    };

    public static PsButtonConflicts Find(DeviceContext pad) => Find(
        pad.Seen,
        pad.Seen != EmulationTarget.None
            && pad.Profile.Emulation.HideRealController
            && AppPlatform.Current.Hiding.IsAvailable(out _),
        SteamRuns,
        () => AppPlatform.Current.GameBarOpensWithPad);

    /// <param name="seen">Emulated controller.</param>
    /// <param name="isHidden">
    /// The physical controller is hidden. The emulated one never forwards a PS press that was used by the app.
    /// </param>
    internal static PsButtonConflicts Find(
        EmulationTarget seen, bool isHidden, Func<bool> steamRuns, Func<bool> gameBarOpens) =>
        new(!isHidden && steamRuns(), seen is EmulationTarget.Xbox360 or EmulationTarget.XboxSeries && gameBarOpens());

    private static bool SteamRuns()
    {
        var found = Process.GetProcessesByName("steam");
        foreach (var process in found)
        {
            process.Dispose();
        }

        return found.Length > 0;
    }
}
