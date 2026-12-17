// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Numerics;
using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;
using Dualsmith.Platform;
using Microsoft.UI.Dispatching;
using Rectangle = System.Drawing.Rectangle;

namespace Dualsmith.Tray;

/// <summary>
/// Shows the app's own notifications one at a time without taking focus. <see cref="DesktopNotices"/> decides whether
/// they may be shown.
/// </summary>
internal sealed partial class NoticeWindow : EdgeWindow
{
    private const double NoticeWidth = 396, ScrollEndSeconds = 0.15, UsualSeconds = 5;

    private readonly NoticeQueue _queue = new();
    private readonly Func<Notice, (PadSkin Skin, DualSenseDevice? Device)> _padOf;
    private readonly Action<Notice> _clicked;
    private readonly NoticeCard _card = new();
    private readonly DispatcherQueueTimer _timer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private bool _isClosing;
    private double _seconds = UsualSeconds;
    private NoticeSwipe? _swipe;
    private double _scrolled, _scrolledAt;

    /// <param name="padOf">Returns the controller for the picture. The device is null if it has disconnected.</param>
    /// <param name="clicked">Called when a notification is clicked.</param>
    public NoticeWindow(Func<Notice, (PadSkin Skin, DualSenseDevice? Device)> padOf, Action<Notice> clicked)
        : base(NoticeWidth)
    {
        (_padOf, _clicked) = (padOf, clicked);
        X11.SetNotificationType(Handle);

        Card.Child = _card;
        _card.Closed += () => SlideOut(Away, SlideMotion.Out);
        _card.Pressed += StartSwipe;
        _card.Dragged += FollowSwipe;
        _card.Released += () => EndSwipe(isLetGo: true);
        _card.Interrupted += () => EndSwipe(isLetGo: false);
        _card.Scrolled += Scroll;

        _timer = DispatcherQueue.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(100);
        _timer.Tick += (_, _) => Logged.Run(() =>
        {
            EndScroll();
            var isHeld = _card.IsUnderMouse || _swipe != null;
            if (!_isClosing && _queue.IsOver(Now, _seconds, isHeld))
            {
                SlideAway(Away, SlideMotion.Out);
            }
        });
    }

    /// <summary>A notification is visible or waiting.</summary>
    public bool IsBusy => IsOpen || _queue.Shown != null;

    private double Now => _clock.Elapsed.TotalSeconds;

    private static AppSettings Wanted => AppServices.Settings.Settings;

    protected override void DrawCard() => _card.Draw();

    protected override X11.Monitor Where => X11.Monitors.FirstOrDefault();

    protected override System.Drawing.Point PlaceIn(
        X11.Monitor screen, Rectangle area, System.Drawing.Size size) => new(
        NoticePlace.IsRight(Wanted.NoticeCorner) ? area.Right - size.Width : area.X,
        NoticePlace.IsTop(Wanted.NoticeCorner) ? area.Y : area.Bottom - size.Height);

    // Hidden position beyond the nearest screen edge.
    private Vector2 HiddenPlace => new(NoticePlace.IsRight(Wanted.NoticeCorner) ? Far.X : -Far.X, 0);

    // The start position of the animation.
    private Vector2 Away => Wanted.NoticeWay == NoticeWay.Side
        ? HiddenPlace
        : new Vector2(0, NoticePlace.IsTop(Wanted.NoticeCorner) ? -Far.Y : Far.Y);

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
            ApplyTheme();
            _card.Show(n, skin, device);
            _isClosing = false;
            _swipe = null;
            _scrolledAt = 0;
            _queue.Start(Now);
            _timer.Start();

            if (IsOpen)
            {
                SlideTo(default, SlideMotion.NoticeIn);
            }
            else
            {
                ShowHidden(takesFocus: false);
                // A game may have opened since the last notification.
                X11.Raise(Handle);
                DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
                {
                    At = Away;
                    SlideTo(default, SlideMotion.NoticeIn);
                });
            }

            _card.Announce();
        }
        catch (Exception ex)
        {
            ErrorLog.Once("Notification window", ex);
        }
    }

    // Follows the theme, duration and transparency of the desktop notifications, regardless of the app theme.
    private void ApplyTheme()
    {
        Root.RequestedTheme = DesktopLook.IsLight ? ElementTheme.Light : ElementTheme.Dark;
        ShowBackdrop(DesktopLook.IsLight);
        _seconds = (DesktopSettings.IsKde ? PlasmaNotices.Seconds() : null) ?? UsualSeconds;
    }

    private void SlideOut(Vector2 to, SlideMotion motion, Action<Notice>? then = null)
    {
        if (_isClosing || _queue.Shown is not { } n) return;

        SlideAway(to, motion);
        then?.Invoke(n);
    }

    private void SlideAway(Vector2 to, SlideMotion motion)
    {
        _isClosing = true;
        _timer.Stop();
        SlideTo(to, motion, Finish);
    }

    private void Finish()
    {
        if (!_isClosing) return;

        HideNow();
        _card.Clear();

        if (_queue.Next() != null)
        {
            Present();
        }
    }

    private void StartSwipe(double x)
    {
        if (_isClosing) return;

        _swipe = new NoticeSwipe(NoticePlace.IsRight(Wanted.NoticeCorner), NoticeWidth);
        _swipe.Start(x, Now);
    }

    private void FollowSwipe(double x)
    {
        if (_swipe is not { } swipe) return;

        swipe.Move(x, Now);
        if (swipe.Offset == 0) return;

        StopSlide();
        At = new Vector2((float)swipe.Offset, 0);
    }

    private void EndSwipe(bool isLetGo)
    {
        if (_swipe is not { } swipe) return;

        _swipe = null;
        switch (isLetGo ? swipe.End(Now) : SwipeEnd.Back)
        {
            case SwipeEnd.Click: SlideOut(Away, SlideMotion.Out, _clicked); break;
            case SwipeEnd.Away: SlideOut(HiddenPlace, SlideMotion.PushedOut); break;
            default: SlideTo(default, SlideMotion.NoticeIn); break;
        }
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

        _scrolled += by;
        _scrolledAt = Now;
        FollowSwipe(_scrolled);
    }

    // There is no event for lifting the fingers off the touchpad.
    private void EndScroll()
    {
        if (_scrolledAt == 0 || Now - _scrolledAt < ScrollEndSeconds) return;

        _scrolledAt = 0;
        EndSwipe(isLetGo: true);
    }
}
