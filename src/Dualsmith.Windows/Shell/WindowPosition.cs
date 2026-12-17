// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Microsoft.UI.Windowing;
using Windows.Graphics;

namespace Dualsmith.Shell;

/// <summary>Saves and restores the window position and enforces a minimum size.</summary>
internal sealed class WindowPosition
{
    // Minimum size for the calibration dialogs and the button map.
    private const int MinWidth = 720, MinHeight = 660;
    private const int UsualWidth = 1360, UsualHeight = 940;

    private readonly AppWindow _window;
    private readonly WindowFrame _frame;
    // When shown for the first time.
    private bool _maximize;

    public WindowPosition(AppWindow window, WindowFrame frame)
    {
        _window = window;
        _frame = frame;
        LimitSize();
        Restore();
        _window.Changed += (_, e) =>
        {
            if (e.DidPositionChange || e.DidSizeChange || e.DidPresenterChange)
            {
                Save();
            }
        };
    }

    private double Scale => GetDpiForWindow(_frame.Handle) / 96.0;

    /// <summary>In physical pixels, so it has to be updated for each monitor. Never larger than the monitor.</summary>
    public void LimitSize()
    {
        if (_window.Presenter is not OverlappedPresenter presenter) return;

        var area = DisplayArea.GetFromWindowId(_window.Id, DisplayAreaFallback.Nearest).WorkArea;
        presenter.PreferredMinimumWidth = Math.Min((int)(MinWidth * Scale), area.Width);
        presenter.PreferredMinimumHeight = Math.Min((int)(MinHeight * Scale), area.Height);
    }

    /// <summary>Restores the last position.</summary>
    public void Show(Action activate)
    {
        if (_maximize)
        {
            (_window.Presenter as OverlappedPresenter)?.Maximize();
        }

        _maximize = false;
        activate();
        Save();
    }

    private static DisplayArea? GetMonitor(WindowPlace place) =>
        DisplayArea.GetFromRect(new(place.X, place.Y, place.Width, place.Height), DisplayAreaFallback.None);

    // Restores the last position. Centred on the first start, or if the monitor is no longer connected.
    private void Restore()
    {
        if (AppServices.Settings.Settings.Window is not { } was || GetMonitor(was) is not { WorkArea: var area })
        {
            Center();
            return;
        }

        var p = was.Fit((area.X, area.Y, area.Width, area.Height));
        var place = new RectInt32(p.X, p.Y, p.Width, p.Height);
        _window.MoveAndResize(place);
        // The first call may have changed the size because of a different DPI.
        _window.MoveAndResize(place);
        _maximize = p.Maximized;
    }

    private void Center()
    {
        var area = DisplayArea.GetFromWindowId(_window.Id, DisplayAreaFallback.Primary).WorkArea;
        var width = Math.Min((int)(UsualWidth * Scale), area.Width);
        var height = Math.Min((int)(UsualHeight * Scale), area.Height);
        _window.MoveAndResize(
            new RectInt32(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height));
    }

    private void Save()
    {
        if (_maximize || !_window.IsVisible || _frame.IsMinimized) return;
        if (_window.Presenter is not OverlappedPresenter { State: var state }) return;

        var settings = AppServices.Settings.Settings;
        var at = _window.Position;
        var size = _window.Size;
        var place = state switch
        {
            OverlappedPresenterState.Restored => new WindowPlace(at.X, at.Y, size.Width, size.Height, false),
            OverlappedPresenterState.Maximized when settings.Window is { } w => w with { Maximized = true },
            _ => settings.Window,
        };
        if (place == settings.Window) return;

        settings.Window = place;
        AppServices.Settings.Save();
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr window);
}
