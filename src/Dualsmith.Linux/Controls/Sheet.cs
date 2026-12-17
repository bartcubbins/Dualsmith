// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Drawing;
using SkiaSharp;

namespace Dualsmith.Controls;

/// <summary>Canvas for drawing a picture that is saved to a file. Coordinates are in pixels.</summary>
internal sealed class Sheet : IDisposable
{
    private static readonly SKTypeface[] Fonts = [.. LoadFonts()];

    private readonly SKSurface _surface;
    private readonly SKCanvas _canvas;

    public Sheet(int width, int height, Color paper)
    {
        _surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        _canvas = _surface.Canvas;
        _canvas.Clear(ToSkia(paper));
    }

    // The font file contains both weights.
    private static IEnumerable<SKTypeface> LoadFonts()
    {
        var file = Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts", "Geist.ttc");
        for (var i = 0; SKTypeface.FromFile(file, i) is { } font; i++)
        {
            yield return font;
        }
    }

    private static SKColor ToSkia(Color c) => new(c.R, c.G, c.B, c.A);

    private static SKRect ToSkia(RectangleF r) => SKRect.Create(r.X, r.Y, r.Width, r.Height);

    private static SKPaint Fill(Color color) => new() { Color = ToSkia(color), IsAntialias = true };

    public void Box(Color color, RectangleF place, float radius)
    {
        using var fill = Fill(color);
        _canvas.DrawRoundRect(ToSkia(place), radius, radius, fill);
    }

    public void Dot(Color color, PointF middle, float radius)
    {
        using var fill = Fill(color);
        _canvas.DrawCircle(middle.X, middle.Y, radius, fill);
    }

    public void Picture(string file, RectangleF place)
    {
        using var picture = SKImage.FromEncodedData(file);
        _canvas.DrawImage(picture, ToSkia(place), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
    }

    /// <summary>Rounded caps and joins.</summary>
    public void Line(Color color, float width, params PointF[] points)
    {
        using var pen = new SKPaint
        {
            Style = SKPaintStyle.Stroke,
            Color = ToSkia(color),
            StrokeWidth = width,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round,
            IsAntialias = true
        };
        using var way = new SKPathBuilder();
        // Align to pixel centres, otherwise thin lines are blurred.
        way.AddPoly([.. points.Select(p => new SKPoint(p.X + 0.5f, p.Y + 0.5f))], false);
        using var path = way.Detach();
        _canvas.DrawPath(path, pen);
    }

    /// <summary>Wraps to the available width.</summary>
    public void Text(
        string text, float size, bool isStrong, Color color, RectangleF place,
        HorizontalAlignment align = HorizontalAlignment.Left)
    {
        using var font = new SKFont(Fonts.First(f => f.FontWeight >= 600 == isStrong), size)
        {
            Hinting = SKFontHinting.None,
            Subpixel = true
        };
        using var ink = Fill(color);
        var (part, side) = align switch
        {
            HorizontalAlignment.Center => (0.5f, SKTextAlign.Center),
            HorizontalAlignment.Right => (1f, SKTextAlign.Right),
            _ => (0f, SKTextAlign.Left)
        };
        var baseline = place.Y - font.Metrics.Ascent;
        var rows = Math.Max(1, (int)(place.Height / font.Spacing));

        foreach (var line in Lines(text, font, place.Width, rows))
        {
            _canvas.DrawText(line, place.X + place.Width * part, baseline, side, font, ink);
            baseline += font.Spacing;
        }
    }

    private static List<string> Lines(string text, SKFont font, float width, int max)
    {
        List<string> lines = [];
        foreach (var paragraph in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = "";
            foreach (var word in paragraph.Split(' '))
            {
                var longer = line == "" ? word : $"{line} {word}";
                if (line == "" || font.MeasureText(longer) <= width)
                {
                    line = longer;
                    continue;
                }

                lines.Add(line);
                line = word;
            }

            lines.Add(line);
        }

        var shown = lines.Take(max).ToList();
        if (lines.Count > max || font.MeasureText(shown[^1]) > width)
        {
            shown[^1] = Shortened(shown[^1], font, width);
        }

        return shown;
    }

    private static string Shortened(string line, SKFont font, float width)
    {
        while (line != "" && font.MeasureText(line + "...") > width)
        {
            line = line[..^1];
        }

        return line.TrimEnd() + "...";
    }

    public byte[] ToPng()
    {
        using var image = _surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    public void Dispose() => _surface.Dispose();
}
