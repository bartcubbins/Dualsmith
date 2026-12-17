// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Drawing;

namespace Dualsmith.Platform;

/// <summary>
/// Blur region for a card with rounded corners. X11 regions consist of rectangles, so the corners are approximated line
/// by line.
/// </summary>
internal static class BlurRegion
{
    /// <param name="card">Bounds of the card in the window, in pixels.</param>
    /// <param name="window">Clips the region to the window.</param>
    public static Rectangle[] Create(Rectangle card, int radius, Size window)
    {
        if (card.Width <= 0 || card.Height <= 0) return [];

        radius = Math.Min(radius, Math.Min(card.Width, card.Height) / 2);
        List<Rectangle> all = [new(card.X, card.Y + radius, card.Width, card.Height - 2 * radius)];

        for (var line = 0; line < radius; line++)
        {
            var up = radius - line - 0.5;
            var inset = (int)Math.Ceiling(radius - Math.Sqrt(radius * radius - up * up));
            var (x, width) = (card.X + inset, card.Width - 2 * inset);
            all.Add(new Rectangle(x, card.Y + line, width, 1));
            all.Add(new Rectangle(x, card.Bottom - 1 - line, width, 1));
        }

        var visible = new Rectangle(Point.Empty, window);
        return [.. all.Select(r => Rectangle.Intersect(r, visible)).Where(r => r is { Width: > 0, Height: > 0 })];
    }
}
