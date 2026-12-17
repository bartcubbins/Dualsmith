// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Drawing;
using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Dualsmith.Platform;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;

namespace Dualsmith.Shell;

/// <summary>Saves and restores the window position and enforces a minimum size.</summary>
internal sealed class WindowPosition
{
    // Minimum size for the calibration dialogs and the button map.
    private const int MinWidth = 720, MinHeight = 660;
    private const int UsualWidth = 1360, UsualHeight = 940;

    private readonly AppWindow _window;
    private readonly WindowFrame _frame;

    // When a window is maximised, the size changes before the state, so evaluate both a moment later.
    private readonly DispatcherQueueTimer _soon;

    // Some desktops apply the requested position to the frame, others to the client area. The offset must not
    // accumulate with every start.
    private Point _asked;
    private Point? _got;
    // When shown for the first time.
    private bool _maximize;
    private Size _min, _tooSmall;

    public WindowPosition(AppWindow window, WindowFrame frame)
    {
        (_window, _frame) = (window, frame);
        LimitSize();
        Restore();
        _soon = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _soon.Interval = TimeSpan.FromMilliseconds(500);
        _soon.IsRepeating = false;
        _soon.Tick += (_, _) => Save();
        _window.Changed += (_, _) => _soon.Start();
    }

    /// <summary>In physical pixels, so it has to be updated for each monitor.</summary>
    public void LimitSize()
    {
        if (_window.Presenter is not OverlappedPresenter presenter) return;

        var area = X11.GetMonitor(X11.GetPlace(_frame.Handle)).Free;
        _min = new Size(
            Math.Min((int)(MinWidth * _frame.Scale), area.Width),
            Math.Min((int)(MinHeight * _frame.Scale), area.Height));
        presenter.PreferredMinimumWidth = _min.Width;
        presenter.PreferredMinimumHeight = _min.Height;
    }

    /// <summary>Restores the last position.</summary>
    public void Show(Action activate)
    {
        if (!X11.IsShown(_frame.Handle))
        {
            // The position is lost while the window is hidden.
            X11.RequestPosition(_frame.Handle, _asked);
        }

        X11.RequestDecorations(_frame.Handle);
        activate();
        if (_maximize)
        {
            (_window.Presenter as OverlappedPresenter)?.Maximize();
        }

        _maximize = false;
        _soon.Start();
    }

    // Restores the last position. Centred on the first start, or if the monitor is no longer connected.
    private void Restore()
    {
        var was = AppServices.Settings.Settings.Window;
        var before = was == null ? default : new Rectangle(was.X, was.Y, was.Width, was.Height);
        var monitor = X11.Monitors.Find(m => m.Free.IntersectsWith(before));

        if (was == null || monitor == default)
        {
            var free = X11.Monitors.FirstOrDefault().Free;
            var width = Math.Min((int)(UsualWidth * _frame.Scale), free.Width);
            var height = Math.Min((int)(UsualHeight * _frame.Scale), free.Height);
            MoveTo(new Rectangle(
                free.X + (free.Width - width) / 2, free.Y + (free.Height - height) / 2, width, height));
            return;
        }

        var area = monitor.Free;
        var place = was.Fit((area.X, area.Y, area.Width, area.Height));
        MoveTo(new Rectangle(place.X, place.Y, place.Width, place.Height));
        _maximize = place.Maximized;
    }

    private void MoveTo(Rectangle place)
    {
        _asked = place.Location;
        X11.Resize(_frame.Handle, place.Size);
    }

    private void Save()
    {
        if (!X11.IsShown(_frame.Handle) || _window.Presenter is not OverlappedPresenter { State: var state }) return;

        var settings = AppServices.Settings.Settings;
        var now = X11.GetPlace(_frame.Handle);
        if (state == OverlappedPresenterState.Restored)
        {
            // Some desktops, including WSLg, ignore the minimum size and move a closing window outside of all monitors.
            if (!X11.Monitors.Exists(m => m.All.IntersectsWith(now))) return;

            if (now.Size != _tooSmall && (now.Width < _min.Width || now.Height < _min.Height))
            {
                // Only try once, because some desktops enforce their own size.
                _tooSmall = now.Size;
                X11.Resize(
                    _frame.Handle,
                    new Size(Math.Max(now.Width, _min.Width), Math.Max(now.Height, _min.Height)));
                // Called again with the new size.
                return;
            }

            // Position to request next time in order to get the current one.
            var got = _got ??= now.Location;
            _asked.Offset(now.X - got.X, now.Y - got.Y);
            _got = now.Location;
        }

        var place = state switch
        {
            OverlappedPresenterState.Restored => new WindowPlace(_asked.X, _asked.Y, now.Width, now.Height, false),
            OverlappedPresenterState.Maximized when settings.Window is { } w => w with { Maximized = true },
            _ => settings.Window,
        };
        if (place == settings.Window) return;

        settings.Window = place;
        AppServices.Settings.Save();
    }
}
