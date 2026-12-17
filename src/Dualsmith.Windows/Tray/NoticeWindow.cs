// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;
using Dualsmith.Platform;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace Dualsmith.Tray;

/// <summary>
/// Shows the app's own notifications one at a time without taking focus. <see cref="DesktopNotices"/> decides whether
/// they may be shown.
/// </summary>
public sealed class NoticeWindow
{
    private const double NoticeWidth = 396, LowestHeight = 120, Gap = 12;
    private const double DrawSeconds = 0.15, ScrollEndSeconds = 0.15;
    private const double UsualSeconds = 5;
    private const uint GetMessageDuration = 0x2016;

    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);

    [DllImport("user32.dll")] private static extern bool SystemParametersInfoW(
        uint action, uint parameter, out uint value, uint flags);

    private readonly NoticeQueue _queue = new();
    private readonly Func<Notice, (PadSkin Skin, DualSenseDevice? Device)> _padOf;
    private readonly NoticeCard _card = new();
    private readonly Grid _root = new();
    private readonly TopWindow _window;
    private readonly WindowBackdrop _backdrop;
    private readonly DispatcherQueueTimer _timer;
    private readonly FrameLimit _limit = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew(), _slide = new();
    private SlideMotion _motion = SlideMotion.NoticeIn;
    // Screen positions in pixels: final position, hidden position outside of the screen, current position, and the
    // start of the current animation.
    private Point _open, _away, _at, _from, _to;
    private Size _size;
    private bool _isSliding, _isClosing, _isDrawing, _isOverGame;
    private NoticeSwipe? _swipe;
    private double _scrolled, _scrolledAt;

    /// <param name="padOf">Returns the controller for the picture. The device is null if it has disconnected.</param>
    /// <param name="clicked">Called when a notification is clicked.</param>
    public NoticeWindow(Func<Notice, (PadSkin Skin, DualSenseDevice? Device)> padOf, Action<Notice> clicked)
    {
        _padOf = padOf;
        // Size the card to its content instead of the window.
        _root.Children.Add(new StackPanel { Children = { _card } });
        _window = new TopWindow("Dualsmith", _root);
        _backdrop = new WindowBackdrop(_window.Source, _root);

        _card.SizeChanged += (_, _) => Place();
        _card.Closed += () => SlideOut(_away, SlideMotion.Out, null);
        _card.Pressed += StartSwipe;
        _card.Dragged += FollowSwipe;
        _card.Released += () => EndSwipe(true);
        _card.Interrupted += () => EndSwipe(false);
        _card.Scrolled += Scroll;

        _timer = _root.DispatcherQueue.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(100);
        _timer.Tick += (_, _) => Logged.Run(() =>
        {
            EndScroll();
            var isHeld = _card.IsUnderMouse || _swipe != null;
            if (!_isClosing && _queue.IsOver(Now, Seconds(), isHeld))
            {
                SlideAway(_away, SlideMotion.Out);
            }
        });

        void SlideOut(Point to, SlideMotion motion, Action<Notice>? then)
        {
            if (_isClosing || _queue.Shown is not { } n) return;

            SlideAway(to, motion);
            // Also removes it from the notification centre.
            DesktopNotices.Remove(n);
            then?.Invoke(n);
        }

        void EndSwipe(bool isLetGo)
        {
            if (_swipe is not { } swipe) return;

            _swipe = null;
            var end = isLetGo ? swipe.End(Now) : SwipeEnd.Back;

            if (end == SwipeEnd.Click)
            {
                SlideOut(_away, SlideMotion.Out, clicked);
            }
            else if (end == SwipeEnd.Away)
            {
                SlideOut(GetHiddenPlace(), SlideMotion.PushedOut, null);
            }
            else
            {
                SlideTo(_open, SlideMotion.NoticeIn);
            }
        }

        // There is no event for the end of a touchpad gesture.
        void EndScroll()
        {
            if (_scrolledAt == 0 || Now - _scrolledAt < ScrollEndSeconds) return;

            _scrolledAt = 0;
            EndSwipe(true);
        }
    }

    /// <summary>A notification is visible or waiting.</summary>
    public bool IsBusy => _queue.Shown != null || _window.AppWindow.IsVisible;

    /// <summary>Hides the window immediately because the app exits.</summary>
    public void HideNow() => _window.AppWindow.Hide();

    private double Now => _clock.Elapsed.TotalSeconds;

    private void StartSwipe(double x)
    {
        if (_isClosing) return;

        _swipe = new NoticeSwipe(NoticePlace.IsRight(Corner), _size.Width);
        _swipe.Start(x, Now);
    }

    private void FollowSwipe(double x)
    {
        if (_swipe is not { } swipe) return;

        swipe.Move(x, Now);
        if (swipe.Offset == 0) return;

        StopSlide();
        _at = new Point(_open.X + (int)Math.Round(swipe.Offset), _open.Y);
        MoveWindow();
    }

    private void Scroll(double by)
    {
        if (_scrolledAt == 0)
        {
            // Being dragged.
            if (_swipe != null) return;

            StartSwipe(0);
            _scrolled = 0;
        }

        _scrolled += by * GetDpiForWindow(_window.Handle) / 96.0;
        _scrolledAt = Now;
        FollowSwipe(_scrolled);
    }

    // Hidden position beyond the nearest screen edge, regardless of the direction of the animation.
    private Point GetHiddenPlace() =>
        NoticePlace.GetHiddenPlace(Corner, GetRect(DisplayArea.Primary.OuterBounds), _open, _size);

    private static NoticeCorner Corner => AppServices.Settings.Settings.NoticeCorner;

    private static bool IsSimple => AppServices.Settings.Settings.SimpleMode;

    // Uses the notification duration from the Windows accessibility settings.
    private static double Seconds() =>
        SystemParametersInfoW(GetMessageDuration, 0, out var seconds, 0) && seconds > 0 ? seconds : UsualSeconds;

    /// <summary>Shows the notification, or queues it.</summary>
    public void Show(Notice n)
    {
        if (_queue.Add(n))
        {
            Present();
        }
    }

    private void Present()
    {
        try
        {
            if (_queue.Shown is not { } n) return;

            var (skin, device) = _padOf(n);
            // Same theme as system notifications, regardless of the app theme.
            _root.RequestedTheme = WindowsPanels.AreLight ? ElementTheme.Light : ElementTheme.Dark;
            _backdrop.ShowAcrylic(AppServices.Settings.Settings.AcrylicClarity);
            _card.Show(n, skin, device);

            _isClosing = false;
            _swipe = null;
            _scrolledAt = 0;
            _isOverGame = PopupFrame.IsCovered(GetRect(DisplayArea.Primary.OuterBounds));
            Place();
            // Without activation.
            _window.AppWindow.Show(false);
            MoveWindow();
            _queue.Start(Now);
            _timer.Start();
            SlideTo(_open, SlideMotion.NoticeIn);
            _card.Announce();

            if (_isDrawing || IsSimple) return;

            _isDrawing = true;
            CompositionTarget.Rendering += OnDrawFrame;
        }
        catch (Exception ex)
        {
            ErrorLog.Once("Notification window", ex);
        }
    }

    private void OnDrawFrame(object? sender, object e)
    {
        if (_limit.IsDue(60))
        {
            _card.Draw();
        }
    }

    private void SlideAway(Point to, SlideMotion motion)
    {
        _isClosing = true;
        _timer.Stop();
        SlideTo(to, motion);
    }

    // Starts from the current position.
    private void SlideTo(Point to, SlideMotion motion)
    {
        (_from, _to, _motion) = (_at, to, motion);
        _slide.Reset();
        if (_isSliding) return;

        _isSliding = true;
        CompositionTarget.Rendering += OnSlideFrame;
    }

    private void StopSlide()
    {
        _isSliding = false;
        CompositionTarget.Rendering -= OnSlideFrame;
    }

    private void OnSlideFrame(object? sender, object e)
    {
        var passed = _slide.Elapsed.TotalSeconds;
        // Starts with the first frame, which may take a moment.
        _slide.Start();
        // Even without an animation the card stays hidden until its content has been drawn.
        var k = !IsSimple ? Math.Min(1, passed / _motion.Seconds)
            : _isClosing || passed > DrawSeconds ? 1
            : 0;
        var eased = _motion.Ease(k);

        int Between(int from, int to) => (int)Math.Round(from + (to - from) * eased);

        _at = new Point(Between(_from.X, _to.X), Between(_from.Y, _to.Y));
        MoveWindow();
        if (k < 1) return;

        StopSlide();
        if (_isClosing)
        {
            Hide();
        }
    }

    private void Hide()
    {
        _window.AppWindow.Hide();
        _backdrop.Clear();

        if (_isDrawing)
        {
            _isDrawing = false;
            CompositionTarget.Rendering -= OnDrawFrame;
        }

        _card.Clear();
        if (_queue.Next() != null)
        {
            Present();
        }
    }

    // In the selected corner, with a margin to the taskbar and the screen edges.
    private void Place()
    {
        var screen = DisplayArea.Primary;
        var work = GetRect(screen.WorkArea);
        var isVisible = _window.AppWindow.IsVisible;

        // Move the hidden window to that screen first to get its DPI.
        if (!isVisible)
        {
            _window.AppWindow.Move(new PointInt32(work.X, work.Y));
        }

        var scale = GetDpiForWindow(_window.Handle) / 96.0;
        _root.Measure(new Windows.Foundation.Size(NoticeWidth, double.PositiveInfinity));
        _size = new Size(
            (int)(NoticeWidth * scale), (int)Math.Ceiling(Math.Max(LowestHeight, _root.DesiredSize.Height) * scale));

        var openBefore = _open;
        _open = NoticePlace.Open(Corner, work, _size, (int)(Gap * scale));
        _away = NoticePlace.GetSlideOutPoint(
            Corner,
            AppServices.Settings.Settings.NoticeWay,
            GetRect(screen.OuterBounds),
            _open,
            _size,
            p => DisplayArea.GetFromPoint(
                new PointInt32(p.X + _size.Width / 2, p.Y + _size.Height / 2), DisplayAreaFallback.None) == null);

        if (!isVisible)
        {
            _at = _away;
        }
        else if (_open != openBefore)
        {
            // The height has changed while visible, so keep the edge next to the screen border.
            _at.Offset(_open.X - openBefore.X, _open.Y - openBefore.Y);
            if (_to == openBefore)
            {
                _to = _open;
            }
        }

        _window.AppWindow.Resize(new SizeInt32(_size.Width, _size.Height));
        MoveWindow();
    }

    private static Rectangle GetRect(RectInt32 r) => new(r.X, r.Y, r.Width, r.Height);

    private void MoveWindow()
    {
        if (_isOverGame)
        {
            PopupFrame.MoveToFront(_window.Handle, _at.X, _at.Y);
        }
        else
        {
            PopupFrame.MoveBehindTaskbar(_window.Handle, _at.X, _at.Y);
        }
    }
}
