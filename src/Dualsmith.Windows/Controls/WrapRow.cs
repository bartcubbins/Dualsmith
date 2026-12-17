// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Dualsmith.Controls;

/// <summary>Horizontal panel that wraps its children.</summary>
public sealed partial class WrapRow : Panel
{
    public double Gap { get; set; } = 8;

    public WrapRow()
    {
    }

    public WrapRow(params UIElement[] children)
    {
        foreach (var c in children)
        {
            Children.Add(c);
        }
    }

    protected override Size MeasureOverride(Size available)
    {
        foreach (var c in Children)
        {
            c.Measure(new Size(available.Width, double.PositiveInfinity));
        }

        return Place(available.Width, null);
    }

    protected override Size ArrangeOverride(Size size)
    {
        Place(size.Width, (child, at) => child.Arrange(at));
        return size;
    }

    // Returns the required size.
    private Size Place(double width, Action<UIElement, Rect>? place)
    {
        var x = 0.0;
        var y = 0.0;
        var line = 0.0;
        var widest = 0.0;
        var start = 0;

        for (var i = 0; i <= Children.Count; i++)
        {
            var end = i == Children.Count;
            if (end || (i > start && x + Children[i].DesiredSize.Width > width))
            {
                // The line height is known now, so centre its children.
                var left = 0.0;
                for (var k = start; k < i; k++)
                {
                    var s = Children[k].DesiredSize;
                    place?.Invoke(Children[k], new Rect(left, y + (line - s.Height) / 2, s.Width, s.Height));

                    if (s.Width > 0)
                    {
                        // Collapsed children leave no gap.
                        left += s.Width + Gap;
                    }
                }

                widest = Math.Max(widest, left - Gap);
                if (end) break;

                x = 0;
                y = y + line + Gap;
                line = 0;
                start = i;
            }

            if (Children[i].DesiredSize.Width > 0)
            {
                x += Children[i].DesiredSize.Width + Gap;
            }

            line = Math.Max(line, Children[i].DesiredSize.Height);
        }

        return new Size(Math.Max(0, widest), y + line);
    }
}
