// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Settings;

namespace Dualsmith.ViewModels;

/// <summary>
/// Tells whether the software calibration currently reaches games. It only works together with emulation.
/// </summary>
/// <param name="Title">Short status.</param>
/// <param name="Text">Explanation and solution.</param>
public sealed record SoftwareCalibrationStatus(bool Works, string Title, string Text)
{
    /// <param name="running">Emulation type, now or with the profile being edited.</param>
    /// <param name="isDraft">The profile is not active.</param>
    public static SoftwareCalibrationStatus From(EmulationSettings e, EmulationTarget running, bool isDraft = false)
    {
        if (running == EmulationTarget.None)
        {
            var moves = e.KeysWithoutEmulation
                && (e.LeftStickAs != StickTarget.Game || e.RightStickAs != StickTarget.Game);
            return new(
                false,
                isDraft ? "calibration.WontWorkInThisProfile" : "calibration.DoesNotWorkNow",
                moves ? "calibration.OnlyKeysAndPointerGetIt" : "calibration.GamesSeeTheControllerItself");
        }

        var name = EmulationViewModel.Choices.First(c => c.Target == running).Name;
        return (e.ApplyStickProcessing, e.ApplyTriggerProcessing) switch
        {
            (false, false) => new(
                false,
                isDraft ? "calibration.WontWorkInThisProfile" : "calibration.DoesNotWorkNow",
                "calibration.TurnedOffInEmulation"),
            (true, false) => new(
                true,
                isDraft ? "calibration.WillWorkInThisProfile" : "calibration.WorksNow",
                Loc.F("calibration.OnlyTheSticks", name)),
            (false, true) => new(
                true,
                isDraft ? "calibration.WillWorkInThisProfile" : "calibration.WorksNow",
                Loc.F("calibration.OnlyTheTriggers", name)),
            _ => new(
                true,
                isDraft ? "calibration.WillWorkInThisProfile" : "calibration.WorksNow",
                Loc.F("calibration.GamesGetIt", name)),
        };
    }
}
