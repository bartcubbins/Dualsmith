// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Drawing;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core;

/// <summary>Position and slide direction of a notification, in pixels.</summary>
public static class NoticePlace
{
    public static bool IsRight(NoticeCorner corner) => corner is NoticeCorner.BottomRight or NoticeCorner.TopRight;

    public static bool IsTop(NoticeCorner corner) => corner is NoticeCorner.TopLeft or NoticeCorner.TopRight;

    /// <param name="work">Work area of the screen.</param>
    /// <param name="gap">Distance to the edges.</param>
    public static Point Open(NoticeCorner corner, Rectangle work, Size size, int gap) => new(
        IsRight(corner) ? work.Right - size.Width - gap : work.X + gap,
        IsTop(corner) ? work.Y + gap : work.Bottom - size.Height - gap);

    /// <summary>Off-screen position next to the visible one.</summary>
    public static Point GetHiddenPlace(NoticeCorner corner, Rectangle screen, Point open, Size size) =>
        new(IsRight(corner) ? screen.Right : screen.X - size.Width, open.Y);

    /// <summary>Where the card slides in from. Uses the other direction if it would cross another monitor.</summary>
    /// <param name="isFree">Returns whether there is no monitor at this position.</param>
    public static Point GetSlideOutPoint(
        NoticeCorner corner, NoticeWay way, Rectangle screen, Point open, Size size, Func<Point, bool> isFree)
    {
        var beside = GetHiddenPlace(corner, screen, open, size);
        var beyond = new Point(open.X, IsTop(corner) ? screen.Y - size.Height : screen.Bottom);
        var (wanted, other) = way == NoticeWay.Side ? (beside, beyond) : (beyond, beside);

        return isFree(wanted) || !isFree(other) ? wanted : other;
    }
}
