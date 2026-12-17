// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Shapes;

namespace Dualsmith.Controls;

/// <summary>Shows how far a trigger is pressed, with a line at the maximum so far.</summary>
public sealed partial class PressColumn : UserControl
{
    private const double Wide = 84, High = 200, Round = 14;

    private readonly Rectangle _fill = new()
    {
        Style = Ui.Style("PlotAccent"),
        VerticalAlignment = VerticalAlignment.Bottom
    };

    private readonly Rectangle _deepest = new()
    {
        Style = Ui.Style("PlotAccent"),
        Height = 3,
        Width = Wide + 16,
        VerticalAlignment = VerticalAlignment.Bottom
    };

    private readonly TextBlock _text = new()
    {
        FontSize = 20,
        FontWeight = FontWeights.SemiBold,
        HorizontalAlignment = HorizontalAlignment.Center
    };

    public PressColumn()
    {
        IsTabStop = false;
        var track = new Rectangle
        {
            Style = Ui.Style("PlotMuted"),
            Opacity = 0.18,
            Width = Wide,
            RadiusX = Round,
            RadiusY = Round
        };
        _fill.Width = Wide;
        var all = Ui.Stack(new Grid { Height = High, Width = Wide + 16, Children = { track, _fill, _deepest } }, _text);
        all.Spacing = 6;
        Content = all;
        Update(0);
    }

    /// <param name="now">0..1</param>
    /// <param name="deepest">Maximum so far, 0..1, 0 = no line.</param>
    public void Update(double now, double deepest = 0)
    {
        _fill.Height = Math.Clamp(now, 0, 1) * High;
        _fill.RadiusX = _fill.RadiusY = Math.Min(Round, _fill.Height / 2);
        _deepest.Opacity = deepest > 0 ? 1 : 0;
        _deepest.Margin = new Thickness(0, 0, 0, Math.Clamp(deepest, 0, 1) * High - 1.5);

        var text = $"{Math.Round(now * 100):0}%";
        if (_text.Text != text)
        {
            _text.Text = text;
        }
    }
}
