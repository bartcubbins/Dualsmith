// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Shapes;

namespace Dualsmith.Controls;

/// <summary>
/// Spectrum analyser: bars rise instantly and fall smoothly, with a peak mark that is held for a moment.
/// </summary>
public sealed partial class SpectrumBars : UserControl
{
    private const double Size = 72, Gap = 4, Corner = 2, Smallest = 3;
    // In seconds. The last one is the fall speed, as a part of the height per second.
    private const double Attack = 0.03, Release = 0.2, PeakHold = 0.6, PeakFall = 0.7;

    private sealed class Bar
    {
        public required Rectangle Fill, Mark;
        public double Value, Peak, PeakAge;
    }

    private readonly Bar[] _bars;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _last;

    public SpectrumBars()
    {
        const int count = Core.Audio.Spectrum.BandCount;
        Height = Size;
        IsTabStop = false;
        var grid = new Grid { ColumnSpacing = Gap };
        _bars = new Bar[count];

        for (var i = 0; i < count; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            _bars[i] = new Bar { Fill = Part(1), Mark = Part(0.45) };
            foreach (var part in new[] { _bars[i].Fill, _bars[i].Mark })
            {
                Grid.SetColumn(part, i);
                grid.Children.Add(part);
            }
        }

        Content = grid;
    }

    private static Rectangle Part(double opacity) => new()
    {
        Style = Ui.Style("PlotAccent"),
        Opacity = opacity,
        Height = Smallest,
        RadiusX = Corner,
        RadiusY = Corner,
        VerticalAlignment = VerticalAlignment.Bottom,
    };

    /// <summary>Call for every frame, 0..1 per bar.</summary>
    public void Follow(ReadOnlySpan<double> levels)
    {
        var now = _clock.Elapsed.TotalSeconds;
        var passed = Math.Min(now - _last, 0.1);
        _last = now;

        for (var i = 0; i < _bars.Length; i++)
        {
            var bar = _bars[i];
            var level = levels[i];
            if (level == 0 && bar.Value == 0 && bar.Peak == 0) continue;

            bar.Value += (level - bar.Value) * (1 - Math.Exp(-passed / (level > bar.Value ? Attack : Release)));
            if (level == 0 && bar.Value < 0.002)
            {
                bar.Value = 0;
            }

            if (bar.Value >= bar.Peak)
            {
                bar.Peak = bar.Value;
                bar.PeakAge = 0;
            }
            else if ((bar.PeakAge += passed) > PeakHold)
            {
                bar.Peak = Math.Max(bar.Value, bar.Peak - PeakFall * passed);
            }

            bar.Fill.Height = Math.Max(Smallest, Size * bar.Value);
            bar.Mark.Margin = new Thickness(0, 0, 0, Math.Max(0, Size * bar.Peak - Smallest));
        }
    }
}
