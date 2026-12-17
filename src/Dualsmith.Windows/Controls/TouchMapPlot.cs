// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;
using Dualsmith.Core.History;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Shapes;

namespace Dualsmith.Controls;

/// <summary>
/// Touchpad divided into cells. Cells that have been touched are filled, current touches are shown on top.
/// </summary>
public sealed partial class TouchMapPlot : UserControl
{
    private const double W = 560, H = 315, Gap = 4, Finger = 34;

    private readonly Rectangle[] _fields = new Rectangle[TouchMap.Columns * TouchMap.Rows];
    private readonly bool[] _felt = new bool[TouchMap.Columns * TouchMap.Rows];
    private readonly Ellipse[] _fingers = new Ellipse[2];

    public TouchMapPlot()
    {
        var canvas = new Canvas { Width = W, Height = H };
        const double width = (W + Gap) / TouchMap.Columns, height = (H + Gap) / TouchMap.Rows;

        for (var i = 0; i < _fields.Length; i++)
        {
            var field = _fields[i] = new Rectangle
            {
                Width = width - Gap,
                Height = height - Gap,
                RadiusX = 5,
                RadiusY = 5
            };
            Canvas.SetLeft(field, i % TouchMap.Columns * width);
            Canvas.SetTop(field, i / TouchMap.Columns * height);
            canvas.Children.Add(field);
            Fill(i, false);
        }

        for (var i = 0; i < 2; i++)
        {
            _fingers[i] = new Ellipse { Width = Finger, Height = Finger, Style = Ui.Style("PlotAccent"), Opacity = 0 };
            canvas.Children.Add(_fingers[i]);
        }

        // Shrinks in a narrow window.
        Content = new Viewbox { Child = canvas, StretchDirection = StretchDirection.DownOnly };
        IsTabStop = false;
    }

    private void Fill(int field, bool felt)
    {
        _felt[field] = felt;
        _fields[field].Style = Ui.Style(felt ? "PlotAccent" : "PlotMuted");
        _fields[field].Opacity = felt ? 0.45 : 0.16;
    }

    public void Update(TouchMap map, InputState s)
    {
        for (var i = 0; i < _fields.Length; i++)
        {
            var felt = map.Felt(i % TouchMap.Columns, i / TouchMap.Columns);
            if (felt != _felt[i])
            {
                Fill(i, felt);
            }
        }

        Show(_fingers[0], s.Touch0);
        Show(_fingers[1], s.Touch1);
    }

    private static void Show(Ellipse finger, TouchPoint at)
    {
        finger.Opacity = at.Active ? 1 : 0;
        if (!at.Active) return;

        Canvas.SetLeft(finger, at.X * W / InputState.TouchpadWidth - Finger / 2);
        Canvas.SetTop(finger, at.Y * H / InputState.TouchpadHeight - Finger / 2);
    }
}
