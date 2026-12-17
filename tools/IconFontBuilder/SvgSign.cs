// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;

/// <summary>A glyph of the font.</summary>
/// <param name="Contours">Closed contours in font units.</param>
sealed record Sign(int Code, int Width, List<Point[]> Contours);

/// <summary>
/// Converts an SVG file to glyph outlines. White strokes are subtracted from the shapes below them. Symbols used in
/// texts, such as arrows and controller buttons, are narrower than the grid and sit on the baseline at its bottom.
/// </summary>
static class SvgSign
{
    // The height of all symbols.
    private const int Grid = 20;

    // The tolerances for combining shapes and for flattening curves, in grid units.
    private const double Exact = 0.002, Smooth = 0.006;

    /// <param name="path">The file name must start with the four-digit code point.</param>
    public static Sign Read(string path)
    {
        var svg = XDocument.Load(path);
        var code = Convert.ToInt32(Path.GetFileName(path)[..4], 16);
        var width = (int)svg.Root!.Attribute("width")! * SignFont.Em / Grid;

        return new Sign(code, width, Contours(Flatten(svg)));
    }

    // Combines all shapes of a file.
    private static Geometry Flatten(XDocument svg)
    {
        var all = Geometry.Empty;
        foreach (var element in svg.Descendants())
        {
            if (Shape(element) is not { } shape) continue;

            var mode = GeometryCombineMode.Union;
            if (element.Attribute("stroke") is { } color)
            {
                shape = shape.GetWidenedPathGeometry(GetPen(element), Exact, ToleranceType.Absolute);
                mode = color.Value == "#fff" ? GeometryCombineMode.Exclude : GeometryCombineMode.Union;
            }

            all = Geometry.Combine(all, shape, mode, null, Exact, ToleranceType.Absolute);
        }

        return all;
    }

    private static Geometry? Shape(XElement element)
    {
        double N(string name) => Number(element, name);

        return element.Name.LocalName switch
        {
            "path" => Geometry.Parse(Spaced(element.Attribute("d")!.Value)),
            "circle" => new EllipseGeometry(new Point(N("cx"), N("cy")), N("r"), N("r")),
            "rect" => new RectangleGeometry(new Rect(N("x"), N("y"), N("width"), N("height")), N("rx"), N("rx")),
            _ => null,
        };
    }

    // WPF cannot parse numbers without a separator, such as "1-2".
    private static string Spaced(string path) =>
        string.Join(' ', Regex.Matches(path, @"[A-Za-z]|-?(\d+\.?\d*|\.\d+)").Select(m => m.Value));

    private static Pen GetPen(XElement element) => new(Brushes.Black, Number(element, "stroke-width"))
    {
        StartLineCap = PenLineCap.Round,
        EndLineCap = PenLineCap.Round,
        LineJoin = PenLineJoin.Round,
    };

    private static double Number(XElement element, string name) =>
        double.Parse(element.Attribute(name)?.Value ?? "0", CultureInfo.InvariantCulture);

    private static List<Point[]> Contours(Geometry shape)
    {
        var contours = shape
            .GetOutlinedPathGeometry(Exact, ToleranceType.Absolute)
            .GetFlattenedPathGeometry(Smooth, ToleranceType.Absolute).Figures
            .Select(f => ToFontUnits([f.StartPoint, .. f.Segments.SelectMany(GetPoints)]))
            .Where(c => c.Length > 2)
            .ToList();

        // TrueType uses the winding direction: outer contours clockwise, holes counterclockwise.
        bool IsOutside(Point[] c) => contours.Count(other => other != c && Contains(other, c[0])) % 2 == 0;

        return [.. contours.Select(c => Area(c) < 0 == IsOutside(c) ? c : [.. c.Reverse()])];
    }

    private static IEnumerable<Point> GetPoints(PathSegment segment) =>
        segment is PolyLineSegment many ? many.Points : [((LineSegment)segment).Point];

    // Rounds to whole units and flips the y axis. Removes duplicate points.
    private static Point[] ToFontUnits(List<Point> points)
    {
        var result = new List<Point>();
        foreach (var p in points)
        {
            var point = new Point(
                Math.Round(p.X * SignFont.Em / Grid), Math.Round((Grid - p.Y) * SignFont.Em / Grid));
            if (result.Count == 0 || result[^1] != point)
            {
                result.Add(point);
            }
        }

        while (result.Count > 1 && result[^1] == result[0])
        {
            result.RemoveAt(result.Count - 1);
        }

        return [.. result];
    }

    // Negative if the points are in clockwise order.
    private static double Area(Point[] contour)
    {
        var sum = 0.0;
        for (var i = 0; i < contour.Length; i++)
        {
            Point a = contour[i], b = contour[(i + 1) % contour.Length];
            sum += a.X * b.Y - b.X * a.Y;
        }

        return sum / 2;
    }

    // Even-odd rule with a ray to the right.
    private static bool Contains(Point[] contour, Point point)
    {
        var isInside = false;
        for (var i = 0; i < contour.Length; i++)
        {
            Point a = contour[i], b = contour[(i + 1) % contour.Length];
            var isLevel = a.Y > point.Y != b.Y > point.Y;
            if (isLevel && point.X < (b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y) + a.X)
            {
                isInside = !isInside;
            }
        }

        return isInside;
    }
}
