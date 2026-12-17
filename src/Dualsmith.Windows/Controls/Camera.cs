// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Microsoft.UI.Xaml;

namespace Dualsmith.Controls;

/// <summary>Scales and moves a rendered element.</summary>
internal static class Camera
{
    /// <summary>
    /// With a RenderTransform, text is rasterised and snapped to whole pixels for every scale, which makes it shake
    /// during the animation. Windows does the same here if the visual is exactly axis-aligned, and clips the bottom row
    /// of small text. An invisible rotation avoids both.
    /// </summary>
    public static void SetView(UIElement picture, double scale, double left, double top, float tilt) =>
        picture.TransformMatrix = Matrix4x4.CreateScale((float)scale)
            * Matrix4x4.CreateRotationZ(tilt)
            * Matrix4x4.CreateTranslation((float)left, (float)top, 0);
}
