// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core;

public enum SwipeEnd { Click, Back, Away }

/// <summary>Swipe gesture that dismisses a notification.</summary>
/// <param name="toTheRight">The closest screen edge is on the right.</param>
/// <param name="width">Width of the notification, in the same unit as the positions.</param>
public sealed class NoticeSwipe(bool toTheRight, double width)
{
    // Below this it is a click.
    private const double StillPart = 0.02;
    // Released beyond this, it is dismissed.
    private const double FarPart = 0.35;
    // In widths: a fast flick is sufficient over any distance.
    private const double FastPerSecond = 1.2;
    // Held still before release: not a flick.
    private const double RestSeconds = 0.1;
    // Resistance in the opposite direction.
    private const double WrongWay = 0.15;

    private double _from, _last, _lastAt, _speed;
    private bool _hasMoved;

    /// <summary>Current offset from the resting position.</summary>
    public double Offset { get; private set; }

    public void Start(double x, double now)
    {
        _from = _last = x;
        _lastAt = now;
    }

    public void Move(double x, double now)
    {
        var passed = now - _lastAt;
        if (passed > 0)
        {
            // Single measurements are too noisy.
            _speed = 0.5 * _speed + 0.5 * (x - _last) / passed;
            _last = x;
            _lastAt = now;
        }

        _hasMoved |= Math.Abs(x - _from) > width * StillPart;
        if (!_hasMoved) return;

        var offset = x - _from;
        Offset = GetDistance(offset) >= 0 ? offset : offset * WrongWay;
    }

    /// <summary>The card was released.</summary>
    public SwipeEnd End(double now)
    {
        if (!_hasMoved) return SwipeEnd.Click;

        var speed = now - _lastAt > RestSeconds ? 0 : GetDistance(_speed);
        var isFar = GetDistance(Offset) > width * FarPart && speed > -width * FastPerSecond;
        var isPushed = GetDistance(Offset) > 0 && speed > width * FastPerSecond;

        return isFar || isPushed ? SwipeEnd.Away : SwipeEnd.Back;
    }

    // Positive towards the edge of the screen.
    private double GetDistance(double x) => toTheRight ? x : -x;
}
