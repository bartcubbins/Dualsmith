// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core;

/// <summary>
/// Shows notifications one at a time. A newer one about the same subject replaces the old one. Independent of windows
/// and time.
/// </summary>
public sealed class NoticeQueue
{
    /// <summary>Shorter display time while other notifications are waiting.</summary>
    public const double ShortSeconds = 2.5;

    private readonly List<Notice> _waiting = [];
    private double _since;

    public Notice? Shown { get; private set; }

    /// <returns>True if the displayed notification has changed.</returns>
    public bool Add(Notice n)
    {
        if (Shown == null || IsSame(Shown, n))
        {
            Shown = n;
            return true;
        }

        var at = _waiting.FindIndex(w => IsSame(w, n));
        if (at >= 0)
        {
            _waiting[at] = n;
        }
        else
        {
            _waiting.Add(n);
        }

        return false;
    }

    /// <summary>The notification has become visible.</summary>
    /// <param name="now">Current time in seconds.</param>
    public void Start(double now) => _since = now;

    /// <param name="seconds">Configured display time.</param>
    /// <param name="isHeld">The pointer is over the notification. The time restarts when it leaves.</param>
    public bool IsOver(double now, double seconds, bool isHeld)
    {
        if (isHeld)
        {
            _since = now;
        }

        return Shown != null && now - _since >= (_waiting.Count > 0 ? Math.Min(ShortSeconds, seconds) : seconds);
    }

    /// <returns>The next notification, or null.</returns>
    public Notice? Next()
    {
        Shown = _waiting.FirstOrDefault();
        if (Shown != null)
        {
            _waiting.RemoveAt(0);
        }

        return Shown;
    }

    private static bool IsSame(Notice a, Notice b) => a.Key == b.Key && a.Kind == b.Kind;
}
