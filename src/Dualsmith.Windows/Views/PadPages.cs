// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;

namespace Dualsmith.Views;

/// <summary>Creates controller pages by their menu tag, for the window and the guides.</summary>
internal static class PadPages
{
    /// <param name="profile">Id of the profile to select, only for the profiles page.</param>
    /// <param name="demo">See <see cref="PageFrame.Demo"/>.</param>
    /// <returns>Null for pages that need no controller.</returns>
    public static PageFrame? Find(
        string tag,
        string? profile,
        DeviceContext? demo = null,
        Action<StepDialog>? takesDialog = null,
        Action<string, string?>? go = null)
    {
        return tag switch
        {
            // Only the model changes quickly, and it is updated in OnSmoothFrame.
            "home" => CreateFrame((f, ctx) => new HomePage(f, ctx), 200),
            "tester" => CreateFrame((f, ctx) => new TesterPage(f, ctx)),
            "calibration" => CreateFrame((f, ctx) => new CalibrationPage(f, ctx)),
            "lighting" => CreateFrame((f, ctx) => new LightingPage(f, ctx), 33),
            "sound" => CreateFrame((f, ctx) => new SoundPage(f, ctx)),
            "trackpad" => CreateFrame((f, ctx) => new TrackpadPage(f, ctx)),
            "emulation" => CreateFrame((f, ctx) => new EmulationPage(f, ctx)),
            "games" => CreateFrame((f, ctx) => new GamesPage(f, ctx, profile), 500),
            "info" => CreateFrame((f, ctx) => new InfoPage(f, ctx), 100),
            _ => null,
        };

        PageFrame CreateFrame(
            Func<PageFrame, DeviceContext, DevicePage> page, double frameMs = 15) => new(page, frameMs)
        {
            Demo = demo,
            TakesDialog = takesDialog,
            Go = go ?? ((to, id) => App.Window?.Open(to, id)),
            Fills = tag == "home",
        };
    }
}
