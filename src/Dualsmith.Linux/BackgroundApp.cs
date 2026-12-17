// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Dualsmith.Core;
using Dualsmith.Core.Background;
using Dualsmith.Core.Effects;
using Dualsmith.Pad3D;
using Dualsmith.Platform;
using Dualsmith.ScreenLight;
using Dualsmith.Tray;

namespace Dualsmith;

/// <summary>The background process on Linux. Does not load Uno.</summary>
internal sealed class BackgroundApp : BackgroundProcess
{
    // The panel may start at the same time.
    private static readonly TimeSpan TrayPatience = TimeSpan.FromSeconds(15);

    private readonly BlockingCollection<Action> _work = [];
    private readonly DesktopTray _tray;
    private readonly DesktopNotices _notices;
    private bool _ends;

    private BackgroundApp() : base(((LinuxPlatform)AppPlatform.Current).AccessChanged, Program.StartNext)
    {
        LightingLayer.Screen = new ScreenMeter(CreateScreenReader, _ => false).GetColor;
        _tray = new DesktopTray(Path.Combine(AppContext.BaseDirectory, "Assets"), CreateMenu, Post);
        _tray.Clicked += at => ShowPopup(at?.X, at?.Y);
        _notices = new DesktopNotices(n => Show(NoticeFeed.GetPage(n)));
    }

    private static IScreenReader CreateScreenReader() =>
        X11.IsWayland ? new WaylandScreenReader() : new X11ScreenReader();

    /// <summary>Returns when the app exits.</summary>
    /// <param name="inTray">Starts without a window.</param>
    public static void Run(bool inTray)
    {
        Action? last;
        using (var app = new BackgroundApp())
        {
            Program.Single.Wanted += () => app.Show(null);
            app.Start(inTray);
            if (inTray)
            {
                _ = app.ShowWithoutTray();
            }

            using var term = PosixSignalRegistration.Create(PosixSignal.SIGTERM, app.End);
            using var stop = PosixSignalRegistration.Create(PosixSignal.SIGINT, app.End);
            app.Work();
            last = app.Last;
        }

        last?.Invoke();
    }

    private void Work()
    {
        var next = Environment.TickCount64;
        while (!_ends)
        {
            var wait = next - Environment.TickCount64;
            if (wait <= 0)
            {
                Try(Step);
                next = Environment.TickCount64 + StepMs;
            }
            else if (_work.TryTake(out var work, (int)wait))
            {
                Try(work);
            }
        }
    }

    protected override bool HasTray => _tray is { IsShown: true };
    protected override string Tip { set => _tray.Tip = value; }
    protected override void Post(Action work) => _work.Add(work);
    protected override void StopLoop() => _ends = true;

    protected override Task<bool> Archive(Notice notice, PadSkin skin) => _notices.Archive(notice, skin);

    protected override void ConfigureWindow(ProcessStartInfo window)
    {
        if (_tray.Accent is { } accent)
        {
            window.ArgumentList.Add(Program.AccentArgument + accent);
        }

        if (Host.DrawsSlowly is { } isSlow)
        {
            window.ArgumentList.Add(Program.DrawingArgument + (isSlow ? Program.Slow : Program.Fast));
        }
    }

    // Started by the desktop at login, so no window should appear. Without a system tray the app could not be reached,
    // so the window starts minimised instead.
    private async Task ShowWithoutTray()
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < TrayPatience)
        {
            if (_tray.IsShown) return;

            await Task.Delay(TimeSpan.FromSeconds(1));
        }

        if (!_tray.IsShown)
        {
            Host.Notify(new(EventKind.ShowMinimized));
        }
    }

    private void End(PosixSignalContext signal)
    {
        // Release the controllers first.
        signal.Cancel = true;
        End();
    }

    public override void Dispose()
    {
        _tray.Dispose();
        base.Dispose();
        _notices.Dispose();
    }
}
