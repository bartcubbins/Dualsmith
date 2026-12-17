// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using Microsoft.UI.Xaml;

namespace Dualsmith.Controls;

/// <summary>Canvas for drawing a picture that is saved to a file. Coordinates are in pixels.</summary>
internal sealed class Sheet : IDisposable
{
    // GDI+ treats the two weights of the app font as separate families.
    private static readonly PrivateFontCollection Fonts = LoadFonts();

    private readonly Bitmap _picture;
    private readonly Graphics _g;

    public Sheet(int width, int height, Color paper)
    {
        _picture = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        _g = Graphics.FromImage(_picture);
        _g.SmoothingMode = SmoothingMode.AntiAlias;
        _g.TextRenderingHint = TextRenderingHint.AntiAlias;
        _g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        _g.Clear(paper);
    }

    private static PrivateFontCollection LoadFonts()
    {
        var fonts = new PrivateFontCollection();
        fonts.AddFontFile(Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts", "Geist.ttc"));

        return fonts;
    }

    public void Box(Color color, RectangleF r, float radius)
    {
        using var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, radius * 2, radius * 2, 180, 90);
        path.AddArc(r.Right - radius * 2, r.Y, radius * 2, radius * 2, 270, 90);
        path.AddArc(r.Right - radius * 2, r.Bottom - radius * 2, radius * 2, radius * 2, 0, 90);
        path.AddArc(r.X, r.Bottom - radius * 2, radius * 2, radius * 2, 90, 90);
        path.CloseFigure();
        using var brush = new SolidBrush(color);
        _g.FillPath(brush, path);
    }

    public void Dot(Color color, PointF middle, float radius)
    {
        using var brush = new SolidBrush(color);
        _g.FillEllipse(brush, middle.X - radius, middle.Y - radius, radius * 2, radius * 2);
    }

    public void Picture(string file, RectangleF place)
    {
        using var picture = Image.FromFile(file);
        _g.DrawImage(picture, place);
    }

    /// <summary>Rounded caps and joins.</summary>
    public void Line(Color color, float width, params PointF[] points)
    {
        using var pen = new Pen(color, width)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        _g.DrawLines(pen, points);
    }

    /// <summary>Wraps to the available width.</summary>
    public void Text(
        string text, float size, bool isStrong, Color color, RectangleF place,
        HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var family = Fonts.Families.First(f => f.Name.EndsWith("SemiBold", StringComparison.Ordinal) == isStrong);
        using var font = new Font(family, size, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(color);
        using var format = new StringFormat(StringFormat.GenericTypographic)
        {
            Trimming = StringTrimming.EllipsisCharacter,
            Alignment = align switch
            {
                HorizontalAlignment.Center => StringAlignment.Center,
                HorizontalAlignment.Right => StringAlignment.Far,
                _ => StringAlignment.Near
            }
        };
        _g.DrawString(text, font, brush, place, format);
    }

    public byte[] ToPng()
    {
        using var stream = new MemoryStream();
        _picture.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    public void Dispose()
    {
        _g.Dispose();
        _picture.Dispose();
    }
}
