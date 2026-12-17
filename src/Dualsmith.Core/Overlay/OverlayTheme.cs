// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;

namespace Dualsmith.Core.Overlay;

/// <summary>
/// Overlay colours. More choices than in the app, as the model does not have to match the real controller.
/// </summary>
public static class OverlayTheme
{
    /// <summary>Setting value for "same as in the app".</summary>
    public const string AsInTheApp = "app";

    public static readonly PadSkin[] All =
    [
        .. PadSkin.All,
        new("all-white", "overlay.AllWhite", 0xE4E4E6, 0xCFCFD3, 0xE4E4E6, 0x8A8A8E),
        new("all-black", "overlay.AllBlack", 0x1B1B1E, 0x161618, 0x101013, 0xB8B8BE),
    ];

    /// <param name="own">Custom skins.</param>
    /// <returns>Null for the skin of the app, or if a custom skin was deleted.</returns>
    public static PadSkin? Find(string id, IReadOnlyList<PadSkin> own) =>
        All.FirstOrDefault(t => t.Id == id) ?? own.FirstOrDefault(t => t.Id == id);

    /// <param name="app">Skin used in the app.</param>
    /// <param name="own">Custom skins.</param>
    public static PadSkin Skin(OverlaySettings s, PadSkin app, IReadOnlyList<PadSkin> own) =>
        Find(s.Theme, own) ?? app;

    /// <summary>Applies the overlay settings to a pose. Shared by the OBS page and the preview in the app.</summary>
    public static void Apply(PadPose pose, OverlaySettings s)
    {
        pose.Scene = PadScene.All[0];
        pose.Behind = s.Glow ? PadBehind.ShadowAndLight : PadBehind.Nothing;
        pose.Accent = Accent(s, pose.Lightbar);
        if (s.Lights) return;

        // Set after the accent, because pressed buttons may use the colour of the lightbar.
        pose.Lightbar = Vector3.Zero;
        pose.PlayerLeds = 0;
    }

    /// <summary>Highlight colour of pressed buttons, sRGB.</summary>
    /// <param name="lightbar">Current colour of the lightbar.</param>
    public static Vector3 Accent(OverlaySettings s, Vector3 lightbar)
    {
        var usual = PadSkin.Rgb(OverlaySettings.UsualHighlight);
        switch (s.Highlight)
        {
            case OverlayHighlight.Own:
                return PadSkin.Rgb(s.HighlightColor);
            case OverlayHighlight.Lightbar:
                // Ignore the brightness, and use a fallback if the light is off, so that presses stay visible.
                var max = MathF.Max(lightbar.X, MathF.Max(lightbar.Y, lightbar.Z));
                return max < 0.02f ? usual : lightbar / max;
            default:
                return usual;
        }
    }
}
