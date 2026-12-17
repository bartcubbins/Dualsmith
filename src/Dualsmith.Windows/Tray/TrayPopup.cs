// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Runtime.InteropServices;
using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Pad3D;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Graphics;

namespace Dualsmith.Tray;

/// <summary>Popup next to the tray icon that contains a <see cref="PopupView"/>. Closes when it loses focus.</summary>
public sealed partial class TrayPopup : Window
{
    private const double PopupWidth = 336, Gap = 12;

    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int process);

    private readonly Func<RectInt32?> _anchor;
    private readonly IntPtr _handle;
    private readonly Grid _root = new();
    private readonly WindowBackdrop _backdrop;
    // Only while open.
    private PopupView? _view;
    private readonly DispatcherQueueTimer _timer;
    private readonly FrameLimit _limit = new();
    private bool _drawing;
    private readonly Stopwatch _slide = new();
    // Position when open.
    private RectInt32 _place;
    // Position behind the taskbar.
    private int _awayY;
    // 0 = hidden, 1 = open; the second one is the start of the current animation.
    private double _shown, _shownBefore;
    private bool _sliding, _closing, _hadFocus;
    private long _hiddenAt;

    public TrayPopup(Func<RectInt32?> anchor)
    {
        _anchor = anchor;
        _handle = WinRT.Interop.WindowNative.GetWindowHandle(this);
        Title = "Dualsmith";
        PopupFrame.SetPopupType(_handle);
        PopupFrame.Apply(_handle);

        Content = _root;
        // It closes when it loses focus.
        _backdrop = new WindowBackdrop(this, _root, isAlwaysActive: true);

        _timer = DispatcherQueue.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(200);
        _timer.Tick += (_, _) => Logged.Run(() =>
        {
            _view?.Refresh();
            HideIfLeft();
        });
        Activated += (_, e) =>
        {
            if (e.WindowActivationState != WindowActivationState.Deactivated)
            {
                _hadFocus = true;
            }
            else
            {
                // The new foreground window is known by then.
                DispatcherQueue.Post(HideIfLeft);
            }
        };
        Closed += (_, _) =>
        {
            _timer.Stop();
            _view?.ReleaseDevice();
            CompositionTarget.Rendering -= OnSlideFrame;
            CompositionTarget.Rendering -= OnDrawFrame;
        };
    }

    public bool IsOpen => AppWindow.IsVisible;

    /// <summary>Hides the popup immediately because the app exits.</summary>
    public void HideNow() => AppWindow.Hide();

    private void OnDrawFrame(object? sender, object e)
    {
        if (_limit.IsDue(60))
        {
            _view?.Draw();
        }
    }

    // Closes the popup when it loses the focus. An open drop-down list is a separate window that takes the focus, so
    // only other programs and the main window count.
    private void HideIfLeft()
    {
        var active = GetForegroundWindow();
        if (!_hadFocus || active == IntPtr.Zero || active == _handle) return;

        GetWindowThreadProcessId(active, out var process);
        if (process != Environment.ProcessId || active == App.Window?.Handle)
        {
            Hide();
        }
    }

    public void Toggle()
    {
        // Clicking the icon first removes the focus, which has just closed the popup.
        if (_closing || Environment.TickCount64 - _hiddenAt < 300) return;

        if (AppWindow.IsVisible)
        {
            Hide();
            return;
        }

        _hadFocus = false;
        _shown = 0;
        ShowView();
        Place();
        Activate();
        SetForegroundWindow(_handle);
        // Activation has raised it above the taskbar.
        MoveWindow();
        _timer.Start();
        if (_drawing || AppServices.Settings.Settings.SimpleMode) return;

        _drawing = true;
        CompositionTarget.Rendering += OnDrawFrame;
    }

    private void Hide()
    {
        if (!AppWindow.IsVisible || _closing) return;

        _closing = true;
        _timer.Stop();
        _hiddenAt = Environment.TickCount64;

        if (_view?.HasEdits == true)
        {
            // The open page may show outdated values.
            App.Window?.ReloadPage();
        }

        Slide();
    }

    // Animates from the current position to the open position, or behind the taskbar when closing.
    private void Slide()
    {
        _shownBefore = _shown;
        _slide.Reset();
        if (_sliding) return;

        _sliding = true;
        // Once per frame of the monitor.
        CompositionTarget.Rendering += OnSlideFrame;
    }

    private void OnSlideFrame(object? sender, object e)
    {
        var motion = _closing ? SlideMotion.Out : SlideMotion.PopupIn;
        var k = AppServices.Settings.Settings.SimpleMode ? 1
            : Math.Min(1, _slide.Elapsed.TotalSeconds / motion.Seconds);
        // Starts with the first frame, which may take a moment.
        _slide.Start();
        _shown = _shownBefore + ((_closing ? 0 : 1) - _shownBefore) * motion.Ease(k);
        MoveWindow();
        if (k < 1) return;

        _sliding = false;
        CompositionTarget.Rendering -= OnSlideFrame;
        if (!_closing) return;

        AppWindow.Hide();
        _backdrop.Clear();
        // Stops 3D rendering.
        CompositionTarget.Rendering -= OnDrawFrame;
        _drawing = false;
        _closing = false;
        // Releases the 3D view. Everything is recreated when opened again.
        _view?.ReleaseDevice();
        _view = null;
        _root.Children.Clear();
    }

    private void MoveWindow() =>
        PopupFrame.MoveBehindTaskbar(_handle, _place.X, (int)Math.Round(_awayY + (_place.Y - _awayY) * _shown));

    private void ShowBackdrop()
    {
        if (AppServices.Settings.Settings.SimpleMode)
        {
            // Solid colour.
            _root.Style = Ui.Style("PopupStyle");
            _backdrop.Clear();
        }
        else
        {
            _root.Style = null;
            _backdrop.ShowAcrylic(AppServices.Settings.Settings.AcrylicClarity);
        }
    }

    private void ShowView()
    {
        App.ApplyTheme(_root);
        ShowBackdrop();
        _root.Children.Clear();
        _view?.ReleaseDevice();

        var view = _view = new PopupView();
        view.CloseWanted += Hide;
        view.OpenWanted += () =>
        {
            Hide();
            App.Screens.Open(null);
        };
        view.SizeChanged += (_, _) => Place();
        view.Loaded += (_, _) =>
        {
            view.Focus(FocusState.Programmatic);
            Slide();
        };
        // Measure the card in a panel with unlimited height. Inside the window its height would be limited, and a
        // controller with more content would be cut off.
        _root.Children.Add(new StackPanel { Children = { view } });
        view.Refresh();
    }

    // Centred on the icon, with a margin to the taskbar and the screen edge.
    private void Place()
    {
        var icon = _anchor();
        var screen = icon is { } i
            ? DisplayArea.GetFromPoint(new PointInt32(i.X, i.Y), DisplayAreaFallback.Nearest)
            : DisplayArea.Primary;
        var area = screen.WorkArea;

        // Move the hidden window to that screen first to get its DPI.
        if (!AppWindow.IsVisible)
        {
            AppWindow.Move(new PointInt32(area.X, area.Y));
        }

        var scale = GetDpiForWindow(_handle) / 96.0;
        _root.Measure(new Size(PopupWidth, double.PositiveInfinity));
        int
            w = (int)(PopupWidth * scale),
            h = (int)Math.Ceiling(Math.Max(100, _root.DesiredSize.Height) * scale),
            gap = (int)(Gap * scale);
        // Taskbar at the top.
        var top = icon is { } b && b.Y < area.Y + area.Height / 2 && area.Y > screen.OuterBounds.Y;
        var x = (icon is { } a ? a.X + a.Width / 2 : area.X + area.Width) - w / 2;

        x = Math.Clamp(x, area.X + gap, Math.Max(area.X + gap, area.X + area.Width - w - gap));
        _place = new RectInt32(x, top ? area.Y + gap : area.Y + area.Height - h - gap, w, h);
        // Off-screen, so that it never covers the taskbar.
        _awayY = top ? screen.OuterBounds.Y - h : screen.OuterBounds.Y + screen.OuterBounds.Height;
        AppWindow.Resize(new SizeInt32(w, h));
        MoveWindow();
    }
}
