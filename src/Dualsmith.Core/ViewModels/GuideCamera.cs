// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.ViewModels;

/// <summary>Section of the app window that the guide camera shows.</summary>
/// <param name="Around">Margin on each side.</param>
public readonly record struct GuideView(double X, double Y, double Width, double Height, double Around);

/// <summary>Guide camera with smooth movement, even when the target changes on the way.</summary>
/// <param name="fullWidth">Size of the miniature window.</param>
public sealed class GuideCamera(double fullWidth, double fullHeight)
{
    private const double Closest = 1.05;
    // About one second per move, as fast as the mouse pointer.
    private const double Speed = 4.6;

    // Interpolate the visible rectangle instead of the zoom factor. This keeps position and size in sync and never
    // shows anything outside of the window.
    private Glide _x, _y, _part;
    private GuideView? _wanted;
    private bool _isThere;

    public double Scale { get; private set; } = 1;
    public double Left { get; private set; }
    public double Top { get; private set; }

    /// <summary>Skips the animation to the next view, for example after a scene change or resize.</summary>
    public void SkipAnimation(bool forget = false)
    {
        _isThere = false;
        if (forget)
        {
            _wanted = null;
        }
    }

    /// <param name="passed">Seconds since the last update.</param>
    /// <param name="width">Size of the view on the page.</param>
    /// <param name="wanted">Target area. Null keeps the previous one while the next is unknown.</param>
    public void Update(double passed, double width, double height, GuideView? wanted)
    {
        _wanted = wanted ?? _wanted;
        var view = _wanted ?? new GuideView(0, 0, fullWidth, fullHeight, 0);

        var all = Math.Min(width / fullWidth, height / fullHeight);
        var fits = Math.Min(width / (view.Width + 2 * view.Around), height / (view.Height + 2 * view.Around));
        var scale = Math.Clamp(fits, all, Math.Max(all, Closest));
        var x = Inside(view.X + view.Width / 2, width / scale, fullWidth);
        var y = Inside(view.Y + view.Height / 2, height / scale, fullHeight);

        if (_isThere)
        {
            _x.Approach(x, passed);
            _y.Approach(y, passed);
            _part.Approach(1 / scale, passed);
        }
        else
        {
            (_x, _y, _part) = (new(x), new(y), new(1 / scale));
            _isThere = true;
        }

        Scale = 1 / _part.Value;
        Left = width / 2 - _x.Value * Scale;
        Top = height / 2 - _y.Value * Scale;
    }

    // Keeps the visible rectangle inside the window.
    private static double Inside(double middle, double seen, double full) =>
        seen >= full ? full / 2 : Math.Clamp(middle, seen / 2, full - seen / 2);

    // Critically damped spring.
    private struct Glide(double value)
    {
        private double _speed;

        public double Value { get; private set; } = value;

        public void Approach(double to, double passed)
        {
            var left = Value - to;
            var pull = (_speed + Speed * left) * passed;
            var rest = Math.Exp(-Speed * passed);
            _speed = (_speed - Speed * pull) * rest;
            Value = to + (left + pull) * rest;
        }
    }
}
