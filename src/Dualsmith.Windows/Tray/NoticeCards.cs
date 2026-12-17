// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Pad3D;
using Dualsmith.Platform;
using Microsoft.UI.Dispatching;

namespace Dualsmith.Tray;

/// <summary>
/// Shows notifications in the app's own window, also over games. The background process decides which ones are shown.
/// </summary>
internal sealed class NoticeCards : IDisposable
{
    private readonly DesktopNotices _desktop;
    private readonly Action<string> _open;
    // Created with the first notification.
    private NoticeWindow? _window;

    /// <summary>A notification is visible or about to be shown.</summary>
    public bool IsShowing => _coming > 0 || _window is { IsBusy: true };

    private int _coming;

    public NoticeFeed Feed { get; }

    /// <param name="open">Opens the app with this page.</param>
    public NoticeCards(DispatcherQueue queue, Action<string> open)
    {
        _open = open;
        _desktop = new DesktopNotices(n => queue.Post(() => Open(n)));
        Feed = new NoticeFeed(Show);
    }

    private void Open(Notice n) => _open(NoticeFeed.GetPage(n));

    /// <summary>Shows a notification from the background process, which has already checked "Do Not Disturb".</summary>
    public void ShowFromBackground(Notice n, PadSkin? skin)
    {
        if (skin != null)
        {
            Feed.SetSkin(n.Key, skin);
        }

        ShowCard(n);
    }

    /// <summary>Prepares the window because a notification is likely to follow.</summary>
    public void EnsureWindow() => _window ??= new NoticeWindow(Feed.GetPad, Open);

    private void ShowCard(Notice n)
    {
        EnsureWindow();
        _window!.Show(n);

        if (AppServices.Settings.Settings.NotifySound)
        {
            NoticeSound.Play(NoticeFeed.GetSound(n));
        }
    }

    private async void Show(Notice n)
    {
        _coming++;
        try
        {
            if (!await _desktop.Archive(n, Feed.GetPad(n).Skin))
            {
                ShowCard(n);
            }
        }
        catch (Exception ex)
        {
            // Not essential.
            ErrorLog.Once("Notification", ex);
        }
        finally
        {
            _coming--;
        }
    }

    public void Dispose()
    {
        _window?.HideNow();
        _desktop.Dispose();
    }
}
