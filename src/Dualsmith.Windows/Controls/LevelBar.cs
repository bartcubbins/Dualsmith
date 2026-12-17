// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Shapes;

namespace Dualsmith.Controls;

/// <summary>
/// Bar for rapidly changing values. ProgressBar animates every change, which makes it jump at high update rates.
/// </summary>
public sealed partial class LevelBar : UserControl
{
    private const double Size = 8;

    private readonly Rectangle
        _track = new() { Style = Ui.Style("PlotMuted"), Opacity = 0.22 },
        _fill = new() { Style = Ui.Style("PlotAccent") };

    private double _value;

    public LevelBar()
    {
        Height = Size;
        IsTabStop = false;

        foreach (var part in new[] { _track, _fill })
        {
            part.Height = Size;
            part.RadiusX = Size / 2;
            part.RadiusY = Size / 2;
        }

        _fill.HorizontalAlignment = HorizontalAlignment.Left;
        Content = new Grid { Children = { _track, _fill } };
        SizeChanged += (_, _) => Draw();
        Draw();
    }

    /// <summary>0..1.</summary>
    public double Value
    {
        get => _value;
        set
        {
            if (value == _value) return;

            _value = Math.Clamp(value, 0, 1);
            Draw();
        }
    }

    private void Draw()
    {
        // Never narrower than its height, which keeps the ends round.
        _fill.Width = _value <= 0 ? 0 : Math.Max(Size, ActualWidth * _value);
    }
}
