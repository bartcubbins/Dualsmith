// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core;

/// <summary>
/// How the popup and the notifications slide in and out, with the times and curves that Microsoft gives for Windows 11:
/// https://learn.microsoft.com/windows/apps/design/signature-experiences/motion
/// </summary>
/// <param name="Seconds">Total duration.</param>
/// <param name="Ease">Easing function, maps 0..1 to 0..1.</param>
public sealed record SlideMotion(double Seconds, Func<double, double> Ease)
{
    /// <summary>Fast start, soft stop.</summary>
    public static readonly SlideMotion PopupIn = new(0.25, FastFirst), NoticeIn = new(0.333, FastFirst);

    /// <summary>Slow start, then accelerates.</summary>
    public static readonly SlideMotion Out = new(0.167, SlowFirst);

    /// <summary>For a swipe, which already has speed.</summary>
    public static readonly SlideMotion PushedOut = new(0.167, FastFirst);

    // cubic-bezier(0, 0, 0, 1).
    private static double FastFirst(double part)
    {
        var t = Math.Cbrt(part);
        return t * t * (3 - 2 * t);
    }

    // cubic-bezier(1, 0, 1, 1), the reverse of FastFirst.
    private static double SlowFirst(double part) => 1 - FastFirst(1 - part);
}
