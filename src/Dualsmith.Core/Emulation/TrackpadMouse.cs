// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Emulation;

/// <summary>Receives simulated mouse input. Replaced in tests.</summary>
public interface IMouseOutput
{
    void Move(int dx, int dy);
    void Left(bool down);
    void Right(bool down);
    /// <summary>120 = one notch, positive = up.</summary>
    void Wheel(int delta);
    /// <summary>120 = one notch, positive = right.</summary>
    void WheelSideways(int delta);
}

/// <summary>
/// Uses the touchpad like a laptop trackpad: move, tap to click, tap and hold to drag, two fingers to scroll or
/// right-click. Distances are in touchpad units, about 37 per millimetre.
/// </summary>
public sealed class TrackpadMouse(IMouseOutput mouse)
{
    // The maximum duration and travel of a tap.
    private const double TapSeconds = 0.22, TapTravel = 45;

    // Touching again within this time after a tap starts a drag.
    private const double TapHoldSeconds = 0.2;

    /// <summary>Clicks to the right of and below this point count as a right click.</summary>
    public const double CornerX = 0.65, CornerY = 0.55;

    // Finger movement that is ignored. Pressing the pad moves the finger more.
    private const double MoveSlop = 22, PressSlop = 35;

    // Finer than a notch, for smooth scrolling.
    private const int WheelStep = 30;

    // In units per second: the minimum speed that starts inertial scrolling, and the speed at which it ends.
    private const double GlideFrom = 400, GlideUntil = 80;

    // The pointer speed is capped above this finger speed.
    private const double FastSwipe = 5000;

    private readonly Lock _lock = new();
    private TouchPoint _finger0, _finger1;
    private double _last;
    private int _fingers, _max;
    private double _touchedAt, _travel, _quietUntil;
    // Since the number of touches changed.
    private double _offsetX, _offsetY;
    // Moved too far for a tap.
    private bool _free;
    private bool _sideways;
    // Clicked during this touch, so it is not a tap.
    private bool _used;
    private bool _pressed, _pressedRight;
    // The button stays down briefly after a tap, so that touching again starts a drag.
    private bool _tapHeld, _dragging;
    private double _tapUntil;
    private double _speed, _moveX, _moveY;
    private double _scrollSpeed, _glide, _wheel;

    /// <summary>Must be called for every report, even without touches, because gestures depend on time.</summary>
    public void Feed(InputState s, TrackpadSettings t)
    {
        if (!s.IsFullReport) return;

        lock (_lock)
        {
            var now = s.ReceivedTicks / (double)Stopwatch.Frequency;
            // No jump after a gap.
            var dt = Math.Clamp(now - _last, 0.0005, 0.05);
            _last = now;

            var d0 = Moved(ref _finger0, s.Touch0);
            var d1 = Moved(ref _finger1, s.Touch1);

            var fingers = (s.Touch0.Active ? 1 : 0) + (s.Touch1.Active ? 1 : 0);
            if (fingers != _fingers)
            {
                CountChanged(fingers, now, t);
            }

            Press(s, fingers);
            if (_tapHeld && !_dragging && now >= _tapUntil)
            {
                EndTap();
            }

            if (fingers > 0)
            {
                Motion(d0, d1, fingers, now, dt, t);
            }
            else
            {
                Glide(dt, t);
            }
        }
    }

    /// <summary>Releases all buttons, for example when the feature is turned off.</summary>
    public void Release()
    {
        lock (_lock)
        {
            EndTap();
            if (_pressed)
            {
                Button(_pressedRight, false);
            }

            _pressed = false;
            _fingers = 0;
            _finger0 = _finger1 = default;
            _glide = _wheel = _moveX = _moveY = 0;
        }
    }

    private static (double X, double Y) Moved(ref TouchPoint last, TouchPoint now)
    {
        var d = last.Active && now.Active && last.Id == now.Id ? (now.X - last.X, now.Y - last.Y) : (0.0, 0.0);
        last = now;
        return d;
    }

    private void CountChanged(int fingers, double now, TrackpadSettings t)
    {
        if (_fingers == 0)
        {
            _touchedAt = now;
            _max = 0;
            _travel = _speed = _glide = 0;
            _used = false;

            _dragging = _tapHeld && fingers == 1;
            if (!_dragging)
            {
                EndTap();
            }
        }
        else if (fingers == 0)
        {
            var tap = t.TapToClick && !_used && now - _touchedAt < TapSeconds && _travel < TapTravel;
            var scrolled = _fingers == 2 && _free && !_pressed;
            // Also finishes a drag.
            EndTap();

            if (tap && _max == 1)
            {
                mouse.Left(true);
                _tapHeld = true;
                _tapUntil = now + TapHoldSeconds;
            }
            else if (tap)
            {
                mouse.Right(true);
                mouse.Right(false);
            }
            else if (scrolled && Math.Abs(_scrollSpeed) > GlideFrom)
            {
                _glide = _scrollSpeed;
            }
        }
        else if (fingers < _fingers)
        {
            // Fingers are never lifted at the same time, so the remaining one must not move the pointer.
            _quietUntil = now + 0.1;
            if (_free && _max == 2 && Math.Abs(_scrollSpeed) > GlideFrom)
            {
                _used = true;
            }
        }

        _fingers = fingers;
        _max = Math.Max(_max, fingers);
        _scrollSpeed = fingers == 0 ? 0 : _scrollSpeed;
        Settle();
    }

    // Ignores the small movement while the finger settles.
    private void Settle()
    {
        _offsetX = _offsetY = 0;
        _free = false;
    }

    private void Press(InputState s, int fingers)
    {
        var pressed = s.IsPressed(Buttons.Touchpad);
        if (pressed == _pressed) return;

        _pressed = pressed;
        if (pressed)
        {
            EndTap();
            _used = true;
            var f = s.Touch0.Active ? s.Touch0 : s.Touch1;
            var corner = f.Active
                && f.X > InputState.TouchpadWidth * CornerX
                && f.Y > InputState.TouchpadHeight * CornerY;
            _pressedRight = fingers >= 2 || corner;
            Settle();
        }

        Button(_pressedRight, pressed);
    }

    private void Motion(
        (double X, double Y) d0, (double X, double Y) d1, int fingers, double now, double dt, TrackpadSettings t)
    {
        double dx, dy;
        if (fingers == 2 && _pressed)
        {
            // One finger holds the button while the other one drags.
            (dx, dy) = Length(d0) >= Length(d1) ? d0 : d1;
        }
        else
        {
            dx = (d0.X + d1.X) / fingers;
            dy = (d0.Y + d1.Y) / fingers;
        }

        if (!_free)
        {
            _offsetX += dx;
            _offsetY += dy;
            var offset = Length((_offsetX, _offsetY));
            _travel = Math.Max(_travel, offset);
            if (offset < (_pressed ? PressSlop : MoveSlop)) return;

            _free = true;
            _sideways = Math.Abs(_offsetX) > Math.Abs(_offsetY);
            return;
        }

        _travel += Length((dx, dy));
        if (fingers == 1 || _pressed)
        {
            if (now >= _quietUntil || _pressed)
            {
                Point(dx, dy, dt, t);
            }
        }
        else if (t.Scroll)
        {
            var d = _sideways ? dx : dy;
            _scrollSpeed += (d / dt - _scrollSpeed) * Follow(dt, 0.04);
            Scroll(d, t);
        }
    }

    private void Point(double dx, double dy, double dt, TrackpadSettings t)
    {
        // Acceleration: slow movements are precise, fast ones cross the screen.
        _speed += (Length((dx, dy)) / dt - _speed) * Follow(dt, 0.03);
        var gain = t.Speed * (t.Acceleration ? 0.35 + 1.15 * Math.Clamp(_speed / FastSwipe, 0, 1) : 0.6);
        _moveX += dx * gain;
        _moveY += dy * gain;

        // Only whole pixels can be sent, so carry over the remainder.
        int x = (int)_moveX, y = (int)_moveY;

        if (x == 0 && y == 0) return;

        mouse.Move(x, y);
        _moveX -= x;
        _moveY -= y;
    }

    private void Scroll(double distance, TrackpadSettings t)
    {
        _wheel += distance * t.ScrollSpeed * (t.NaturalScroll ? 1 : -1);
        var delta = (int)(_wheel / WheelStep) * WheelStep;
        if (delta == 0) return;

        _wheel -= delta;
        if (_sideways)
        {
            mouse.WheelSideways(-delta);
        }
        else
        {
            mouse.Wheel(delta);
        }
    }

    // Inertial scrolling after the fingers were lifted.
    private void Glide(double dt, TrackpadSettings t)
    {
        if (_glide == 0) return;

        Scroll(_glide * dt, t);
        // Decays to a third within 0.25 seconds.
        _glide *= Math.Exp(-dt / 0.25);
        if (Math.Abs(_glide) < GlideUntil)
        {
            _glide = _wheel = 0;
        }
    }

    private void EndTap()
    {
        if (_tapHeld)
        {
            mouse.Left(false);
        }

        _tapHeld = _dragging = false;
    }

    private void Button(bool right, bool down)
    {
        if (right)
        {
            mouse.Right(down);
        }
        else
        {
            mouse.Left(down);
        }
    }

    // The smoothing factor for this time step, independent of the report rate.
    private static double Follow(double dt, double seconds) => 1 - Math.Exp(-dt / seconds);

    private static double Length((double X, double Y) d) => Math.Sqrt(d.X * d.X + d.Y * d.Y);
}
