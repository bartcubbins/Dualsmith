// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Pad3D;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Dualsmith.Controls;

internal static class PaintBrushes
{
    /// <summary>See <see cref="PaintSample"/>.</summary>
    public static LinearGradientBrush Create(PadSkin skin)
    {
        var (end, stops) = PaintSample.Of(skin);
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(end.X, end.Y) };

        foreach (var (at, color) in stops)
        {
            brush.GradientStops.Add(new GradientStop { Offset = at, Color = Ui.ToColor(color) });
        }

        return brush;
    }
}
