// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core;
using Dualsmith.Core.Background;
using Dualsmith.Core.Effects;
using Dualsmith.Pad3D;
using Dualsmith.Platform;
using Dualsmith.Screen;
using Dualsmith.Tray;

namespace Dualsmith;

/// <summary>The background process on Windows. Does not load WinUI.</summary>
internal sealed class BackgroundApp : BackgroundProcess
{
    // WM_ENDSESSION
    private const uint EndSession = 0x16;
    // ENDSESSION_CLOSEAPP
    private const nint OnlyThisApp = 1;

    private readonly HiddenWindow _loop = new();
    private readonly TrayIcon _tray;
    private readonly DesktopNotices _notices;

    private BackgroundApp() : base(() => { }, Program.StartNext)
    {
        LightingLayer.Screen = new ScreenMeter(() => new ScreenReader(), ScreenReader.IsUsual).GetColor;
        _loop.MessageReceived += OnMessage;
        _tray = new TrayIcon(_loop, Path.Combine(AppContext.BaseDirectory, "Assets"), CreateMenu);
        _tray.Clicked += () =>
        {
            var icon = _tray.Bounds;
            ShowPopup(icon?.X + icon?.Width / 2, icon?.Y);
        };
        _notices = new DesktopNotices(n => Show(NoticeFeed.GetPage(n)));
        if (StorePackage.IsUsed)
        {
            MicrosoftStore.Attach(_loop.Handle, _loop.Post);
            // The Store may also update the app on its own.
            StorePackage.RegisterRestart(Autostart.Argument);
        }
    }

    /// <summary>Returns when the app exits.</summary>
    /// <param name="single">Acquired on this thread, which lives as long as the app.</param>
    /// <param name="inTray">Starts without a window.</param>
    /// <param name="companion">Process to exit with, null in normal use.</param>
    public static void Run(SingleInstance single, bool inTray, int? companion)
    {
        Action? last;
        using (var app = new BackgroundApp())
        {
            app.Start(inTray || companion != null);
            ThreadPool.RegisterWaitForSingleObject(
                single.ShowRequest!, (_, _) => app.Show(null), null, Timeout.Infinite, false);
            ThreadPool.RegisterWaitForSingleObject(
                single.QuitRequest!, (_, _) => app.End(), null, Timeout.Infinite, true);
            app.ExitWith(companion);
            app._loop.Run(StepMs, app.Step);
            last = app.Last;
        }

        last?.Invoke();
    }

    private async void ExitWith(int? companion)
    {
        if (companion is not { } id) return;

        try
        {
            using var other = Process.GetProcessById(id);
            await other.WaitForExitAsync();
        }
        catch (ArgumentException)
        {
            // Already exited.
        }

        End();
    }

    private void OnMessage(uint message, nint isSure, nint reason)
    {
        if (message != EndSession || isSure == 0) return;

        if ((reason & OnlyThisApp) != 0)
        {
            Journal.Note("Windows ends the app to replace it");
            End();
            return;
        }

        // Windows is shutting down or the user is signing out: the process will be killed soon.
        Journal.Note("Windows ends the session");
        AppServices.SaveNow();
    }

    protected override bool HasTray => _tray is { IsShown: true };
    protected override string Tip { set => _tray.Tip = value; }
    protected override void Post(Action work) => _loop.Post(work);
    protected override void StopLoop() => _loop.End();
    protected override Task<bool> Archive(Notice notice, PadSkin skin) => _notices.Archive(notice, skin);
    protected override void AllowForeground() => Program.AllowForeground();

    public override void Dispose()
    {
        _tray.Dispose();
        base.Dispose();
        _notices.Dispose();
        _loop.Dispose();
    }
}
