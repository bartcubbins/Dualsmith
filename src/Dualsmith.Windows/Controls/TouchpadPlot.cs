// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Emulation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace Dualsmith.Controls;

/// <summary>Touchpad with the current touches and their trails. Highlighted while pressed.</summary>
public sealed partial class TouchpadPlot : UserControl
{
    private const double
        W = 460,
        H = W * InputState.TouchpadHeight / InputState.TouchpadWidth,
        Edge = 12,
        TrailSeconds = 0.6;

    private readonly Rectangle _pressed = new()
    {
        Width = W,
        Height = H,
        RadiusX = 14,
        RadiusY = 14,
        Style = Ui.Style("PlotAccent"),
        Opacity = 0
    };

    private readonly Finger _first = new("PlotAccent", "PlotLine"), _second = new("PlotMuted", "PlotGrid");
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    public TouchpadPlot()
    {
        var canvas = new Canvas { Width = W + 2 * Edge, Height = H + 2 * Edge };

        void Add(FrameworkElement e, double x = 0, double y = 0)
        {
            Canvas.SetLeft(e, Edge + x);
            Canvas.SetTop(e, Edge + y);
            canvas.Children.Add(e);
        }

        Add(new Rectangle { Width = W, Height = H, RadiusX = 14, RadiusY = 14, Style = Ui.Style("PlotDisk") });
        Add(_pressed);

        double x = W * TrackpadMouse.CornerX, y = H * TrackpadMouse.CornerY;
        Add(new Line
        {
            X1 = x,
            X2 = W,
            Y1 = y,
            Y2 = y,
            Style = Ui.Style("PlotGrid"),
            StrokeDashArray = [3, 3],
            Opacity = 0.6
        });
        Add(new Line
        {
            X1 = x,
            X2 = x,
            Y1 = y,
            Y2 = H,
            Style = Ui.Style("PlotGrid"),
            StrokeDashArray = [3, 3],
            Opacity = 0.6
        });
        var corner = Ui.Note("touchpad.RightButton");
        corner.Width = W - x;
        corner.TextAlignment = TextAlignment.Center;
        corner.Opacity = 0.7;
        Add(corner, x, H - 28);

        foreach (var f in new[] { _second, _first })
        {
            Add(f.Trail.Line);
            Add(f.Dot);
        }

        // Shrinks in a narrow window.
        Content = new Viewbox
        {
            Child = canvas,
            StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this, Loc.T("common.Touchpad"));
    }

    public void Update(InputState s)
    {
        var now = _clock.Elapsed.TotalSeconds;
        _first.Update(s.Touch0, now);
        _second.Update(s.Touch1, now);
        _pressed.Opacity = s.IsPressed(Buttons.Touchpad) ? 0.25 : 0;
    }

    private sealed class Finger(string dot, string trail)
    {
        public readonly Ellipse Dot = new() { Width = 26, Height = 26, Style = Ui.Style(dot), Opacity = 0 };

        public readonly Trail Trail = new(trail, 5, TrailSeconds);
        private byte _id;

        public void Update(TouchPoint p, double now)
        {
            Dot.Opacity = p.Active ? 1 : 0;
            if (!p.Active)
            {
                Trail.RemoveOld(now);
                return;
            }

            if (p.Id != _id)
            {
                // A new touch, not a jump of the current one.
                Trail.Clear();
            }

            _id = p.Id;
            var at = new Point(p.X * W / InputState.TouchpadWidth, p.Y * H / InputState.TouchpadHeight);
            Trail.Add(at, now);
            Canvas.SetLeft(Dot, Edge + at.X - Dot.Width / 2);
            Canvas.SetTop(Dot, Edge + at.Y - Dot.Height / 2);
        }
    }
}
