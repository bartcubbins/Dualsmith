// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

/// <summary>
/// Tray icon: a monochrome controller with a blue touchpad. Based on a 16 x 16 grid, with details aligned to whole
/// pixels to keep them sharp.
/// </summary>
/// <param name="size">In pixels.</param>
sealed class TrayIcon(int size)
{
    private const int Over = Pictures.Over;
    private const float Grid = 16;

    public Bitmap Draw(Color color)
    {
        using var big = new Bitmap(size * Over, size * Over, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(big))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            DrawBody(g, color);

            // Transparent colours cut holes.
            g.CompositingMode = CompositingMode.SourceCopy;
            using var hole = new SolidBrush(Color.Transparent);
            DrawDPad(g, hole);
            DrawButtons(g, hole);

            using var light = new SolidBrush(Color.FromArgb(40, 150, 255));
            g.FillRectangle(light, Box(8, 5.5f, MathF.Round(size / 8f) * 2, MathF.Round(size / 8f)));
        }

        return Pictures.Shrink(big, size);
    }

    private void DrawBody(Graphics g, Color color)
    {
        using var body = AppIcon.Body();
        using var brush = new SolidBrush(color);
        AppIcon.Place(body, size * Over, new PointF(size * Over / 2f, size * Over / 2f));
        g.FillPath(brush, body);
    }

    private void DrawDPad(Graphics g, Brush brush)
    {
        var thick = MathF.Round(size / Grid);
        var length = thick + 2 * MathF.Max(thick, MathF.Round(size / 11f));
        g.FillRectangle(brush, Box(3.5f, 7.5f, length, thick));
        g.FillRectangle(brush, Box(3.5f, 7.5f, thick, length));
    }

    private void DrawButtons(Graphics g, Brush brush)
    {
        if (size < 24)
        {
            // Too small for four buttons.
            var side = size < 20 ? 1 : 2;
            g.FillRectangle(brush, Box(13.5f, 6.5f, side, side));
            g.FillRectangle(brush, Box(11.5f, 8.5f, side, side));

            return;
        }

        const float radius = 0.6f;
        var unit = size * Over / Grid;

        foreach (var (x, y) in new[] { (12.5f, 6f), (14, 7.5f), (12.5f, 9), (11, 7.5f) })
        {
            g.FillEllipse(brush, (x - radius) * unit, (y - radius) * unit, 2 * radius * unit, 2 * radius * unit);
        }
    }

    // Centre position on the grid, width and height in pixels.
    private RectangleF Box(float x, float y, float width, float height) =>
        new(Snap(x - width * 8 / size), Snap(y - height * 8 / size), width * Over, height * Over);

    // Converts grid units to the nearest whole pixel.
    private float Snap(float v) => MathF.Round(v * size / Grid) * Over;
}
