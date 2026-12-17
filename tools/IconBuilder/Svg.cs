// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text;

/// <summary>Writes the layers of the icon as SVG.</summary>
static class Svg
{
    // Point types of GDI+, and the flag that closes a figure.
    private const int Start = 0, Line = 1, Kind = 7, Closed = 0x80;

    public static string Write(IReadOnlyList<Layer> layers)
    {
        var box = $"0 0 {AppIcon.Canvas} {AppIcon.Canvas}";
        var text = new StringBuilder();
        text.Append(
            $"""<svg xmlns="http://www.w3.org/2000/svg" width="1024" height="1024" viewBox="{box}">""").Append('\n');
        text.Append("  <defs>\n");

        foreach (var layer in layers.Where(l => l.Top != l.Low))
        {
            text.Append($"    {Gradient(layer)}\n");
        }

        text.Append("  </defs>\n");
        foreach (var layer in layers)
        {
            var fill = layer.Top == layer.Low ? ColorTranslator.ToHtml(layer.Top) : $"url(#{layer.Name})";
            var shape = $"""<path id="{layer.Name}-shape" fill="{fill}" fill-rule="evenodd" d="{Data(layer.Path)}"/>""";
            text.Append($"  {shape}\n");
        }

        return text.Append("</svg>\n").ToString();
    }

    private static string Gradient(Layer layer)
    {
        var box = layer.Path.GetBounds();
        var ends = $"""x1="0" y1="{Number(box.Top)}" x2="0" y2="{Number(box.Bottom)}" """.TrimEnd();

        string Stop(int offset, Color color) =>
            $"""<stop offset="{offset}" stop-color="{ColorTranslator.ToHtml(color)}"/>""";

        return $"""<linearGradient id="{layer.Name}" gradientUnits="userSpaceOnUse" {ends}>"""
            + Stop(0, layer.Top) + Stop(1, layer.Low) + "</linearGradient>";
    }

    /// <summary>Returns path data for SVG and Android vector drawables.</summary>
    public static string Data(GraphicsPath path)
    {
        var text = new StringBuilder();
        var points = path.PathPoints;
        var types = path.PathTypes;

        string At(int i) => $"{Number(points[i].X)},{Number(points[i].Y)}";

        for (var i = 0; i < points.Length; i++)
        {
            switch (types[i] & Kind)
            {
                case Start:
                    text.Append($"M{At(i)}");
                    break;
                case Line:
                    text.Append($"L{At(i)}");
                    break;
                // A cubic curve has three points.
                default:
                    text.Append($"C{At(i)} {At(i + 1)} {At(i + 2)}");
                    i += 2;
                    break;
            }

            if ((types[i] & Closed) != 0)
            {
                text.Append('Z');
            }
        }

        return text.ToString();
    }

    private static string Number(float v) => MathF.Round(v, 3).ToString(CultureInfo.InvariantCulture);
}
