// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.Background;
using Dualsmith.Shell;
using Dualsmith.Tray;
using Microsoft.UI.Dispatching;
using Windows.Graphics;

namespace Dualsmith;

/// <summary>
/// Windows of this process: tray popup, notifications and main window. The main window is created on demand, because it
/// takes a third of the startup time of the popup.
/// </summary>
internal sealed class Screens
{
    private const int StepMs = 500;

    // In milliseconds: how long the process stays alive after the last window was closed. Longer for windows opened by
    // the user, who may open them again.
    private const int AfterStart = 5000, AfterWindow = 10_000, AfterNotice = 3000;

    private readonly DispatcherQueue _queue;
    private readonly DispatcherQueueTimer _timer;
    private TrayPopup? _popup;
    // Click position.
    private RectInt32? _icon;
    private long _leaveAt = Environment.TickCount64 + AfterStart;
    private bool _isLeaving;
    // Number of events received.
    private int _heard;

    public NoticeCards Notices { get; }

    public Screens(DispatcherQueue queue)
    {
        _queue = queue;
        Notices = new NoticeCards(queue, Open);
        _timer = queue.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(StepMs);
        _timer.Tick += (_, _) => Logged.Run(Step);
    }

    private TrayPopup Popup => _popup ??= new TrayPopup(() => _icon);

    private static WindowSide Background => WindowSide.Current!;

    /// <summary>Connects to the background process, which this process depends on.</summary>
    public void Start()
    {
        Background.Link.EventCame += e => _queue.Post(() => OnWindowEvent(e));
        AppServices.Start();
        Background.Link.Closed.ContinueWith(_ => _queue.Post(ExitWindow));
        _timer.Start();
    }

    private void OnWindowEvent(WindowEvent e)
    {
        _heard++;
        switch (e.What)
        {
            case EventKind.Show: Open(e.Text); break;
            case EventKind.ShowMinimized:
                Open(null);
                App.Window?.Minimize();
                break;
            // Otherwise the window handles it itself.
            case EventKind.Toggle when App.Window == null: Open(null); break;
            case EventKind.Popup:
                _icon = e.X is { } x && e.Y is { } y ? new(x, y, 1, 1) : null;
                Popup.Toggle();
                break;
            case EventKind.Prepare:
                Notices.EnsureWindow();
                _leaveAt = Math.Max(_leaveAt, Environment.TickCount64 + AfterStart);
                break;
            case EventKind.Notice when e.Notice is { } notice: Notices.ShowFromBackground(notice, e.Skin); break;
            case EventKind.Reload: App.Window?.ReloadPage(); break;
            case EventKind.Quit: ExitWindow(); break;
        }
    }

    /// <summary>Shows the main window.</summary>
    /// <param name="page">Null for the last page.</param>
    public void Open(string? page)
    {
        if (_isLeaving) return;

        var window = App.EnsureWindow();
        window.ShowFromTray();
        if (page != null)
        {
            window.Open(page);
        }
    }

    private void Step()
    {
        var hasPopup = _popup is { IsOpen: true };
        Background.IsSeen = hasPopup || App.Window is { IsInFront: true };

        var now = Environment.TickCount64;
        if (hasPopup || App.Window is { IsInTray: false })
        {
            _leaveAt = now + AfterWindow;
        }
        else if (Notices.IsShowing)
        {
            _leaveAt = Math.Max(_leaveAt, now + AfterNotice);
        }
        else if (now >= _leaveAt && !_isLeaving && !AppServices.IsInstalling && !Debugger.IsAttached)
        {
            _ = ExitIfUnseen();
        }
    }

    // Exits when no window is visible, because windows, graphics and pages use a lot of memory. The background process
    // owns the controllers and starts this one again when needed.
    private async Task ExitIfUnseen()
    {
        _isLeaving = true;
        try
        {
            if (await Background.RequestLeave(_heard))
            {
                Quit();
                return;
            }
        }
        catch (Exception ex)
        {
            // The method is not awaited.
            ErrorLog.Once("Leaving", ex);
        }

        _isLeaving = false;
        _leaveAt = Environment.TickCount64 + AfterStart;
    }

    /// <summary>Exits only this process.</summary>
    public void ExitWindow()
    {
        Background.DetachBackground();
        Quit();
    }

    /// <summary>
    /// Exits the app, unless the background process keeps running. Windows are not closed first, because WinUI crashes
    /// if a window is destroyed right after a click on one of its buttons, such as "Exit" in the popup.
    /// </summary>
    public void Quit() => _queue.Post(() =>
    {
        _timer.Stop();
        _popup?.HideNow();
        App.Window?.HideNow();
        Notices.Dispose();
        AppServices.Stop();
        WindowFrame.EndApp();
    });
}
