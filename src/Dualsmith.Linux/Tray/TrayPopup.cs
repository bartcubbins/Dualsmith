// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Platform;
using Microsoft.UI.Dispatching;
using Windows.Graphics;
using Rectangle = System.Drawing.Rectangle;

namespace Dualsmith.Tray;

/// <summary>Popup next to the tray icon that contains a <see cref="PopupView"/>. Closes when it loses focus.</summary>
internal sealed partial class TrayPopup : EdgeWindow
{
    private const double PopupWidth = 336;

    private readonly Func<RectInt32?> _anchor;
    private readonly DispatcherQueueTimer _timer;
    // Only while open.
    private PopupView? _view;
    // Click position.
    private RectInt32? _icon;
    private bool _isClosing, _hadFocus;
    private long _hiddenAt;

    public TrayPopup(Func<RectInt32?> anchor) : base(PopupWidth)
    {
        _anchor = anchor;
        _timer = DispatcherQueue.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(200);
        _timer.Tick += (_, _) => Logged.Run(() => _view?.Refresh());
        FrontWindow.Changed += () => DispatcherQueue.Post(() =>
        {
            if (FrontWindow.Is(Handle))
            {
                _hadFocus = true;
            }
            else if (_hadFocus)
            {
                Hide();
            }
        });
        Closed += (_, _) =>
        {
            _timer.Stop();
            _view?.ReleaseDevice();
        };
    }

    protected override void DrawCard() => _view?.Draw();

    protected override X11.Monitor Where =>
        X11.GetMonitor(_icon is { } at ? new Rectangle(at.X, at.Y, at.Width, at.Height) : default);

    // True if the panel is at the top of the screen.
    private bool IsAtTop
    {
        get
        {
            var (all, free) = Where;
            return free.Y > all.Y
                && (_icon is { } at ? at.Y < all.Y + all.Height / 2 : free.Bottom == all.Bottom);
        }
    }

    /// <summary>Centred on the icon, or in the corner where tray icons usually are.</summary>
    protected override System.Drawing.Point PlaceIn(X11.Monitor screen, Rectangle area, System.Drawing.Size size)
    {
        var x = _icon is { } at ? at.X + at.Width / 2 - size.Width / 2 : area.Right;
        return new System.Drawing.Point(
            Math.Clamp(x, area.X, Math.Max(area.X, area.Right - size.Width)),
            IsAtTop ? area.Y : area.Bottom - size.Height);
    }

    private Vector2 Away => new(0, IsAtTop ? -Far.Y : Far.Y);

    public void Toggle()
    {
        // Clicking the icon first removes the focus, which has just closed the popup.
        if (_isClosing || Environment.TickCount64 - _hiddenAt < 300) return;

        if (IsOpen)
        {
            Hide();
            return;
        }

        _hadFocus = false;
        _icon = _anchor();
        App.ApplyTheme(Root);
        ShowBackdrop(Root.ActualTheme == ElementTheme.Light);
        ShowView();
        X11.SetPopupType(Handle);
        ShowHidden(takesFocus: true);
        _timer.Start();
    }

    private void ShowView()
    {
        var view = _view = new PopupView();
        view.CloseWanted += Hide;
        view.OpenWanted += () =>
        {
            Hide();
            App.Screens.Open(null);
        };
        view.Loaded += (_, _) =>
        {
            view.Focus(FocusState.Programmatic);
            Place();
            At = Away;
            SlideTo(default, SlideMotion.PopupIn);
        };
        Card.Child = view;
        view.Refresh();
    }

    private void Hide()
    {
        if (!IsOpen || _isClosing) return;

        _isClosing = true;
        _timer.Stop();
        _hiddenAt = Environment.TickCount64;

        if (_view?.HasEdits == true)
        {
            // The open page may show outdated values.
            App.Window?.ReloadPage();
        }

        SlideTo(Away, SlideMotion.Out, () =>
        {
            HideNow();
            _isClosing = false;
            // Releases the 3D view. Everything is recreated when opened again.
            _view?.ReleaseDevice();
            _view = null;
            Card.Child = null;
        });
    }
}
