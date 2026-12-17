// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Controls;

/// <summary>Scales and moves a rendered element.</summary>
internal static class Camera
{
    /// <param name="tilt">Radians.</param>
    public static void SetView(UIElement picture, double scale, double left, double top, float tilt)
    {
        if (picture.RenderTransform is not CompositeTransform look)
        {
            picture.RenderTransform = look = new CompositeTransform();
        }

        (look.ScaleX, look.ScaleY) = (scale, scale);
        look.Rotation = tilt * 180 / Math.PI;
        (look.TranslateX, look.TranslateY) = (left, top);
    }
}
