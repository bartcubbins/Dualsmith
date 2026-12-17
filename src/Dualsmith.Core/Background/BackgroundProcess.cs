// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Pad3D;
using Dualsmith.ViewModels;

namespace Dualsmith.Core.Background;

/// <summary>
/// The process that is always running. It handles controllers, emulation, audio, servers, settings and the tray icon.
/// The UI framework is never loaded here, as it alone needs several times the memory. All windows live in a second
/// process that only exists while needed. The platform-specific part is in <c>BackgroundApp</c>.
/// </summary>
internal abstract class BackgroundProcess : IDisposable
{
    /// <summary>Command line argument that starts the window process.</summary>
    public const string WindowArgument = "--window", HiddenArgument = "--hidden";

    protected const int StepMs = 500;
    private const int QuickStepMs = 100;
    private const int LongestEndMs = 3000;

    private readonly NoticeFeed _feed;
    private readonly Timer _next;
    private Process? _window;
    private string? _language;

    protected WindowHost Host { get; }

    /// <summary>Runs last, after everything was saved and released.</summary>
    protected Action? Last { get; private set; }

    /// <param name="startNext">Restarts the app after this process has exited.</param>
    protected BackgroundProcess(Action accessChanged, Action startNext)
    {
        FollowLanguage();
        Host = new WindowHost(Launch, () => HasTray, accessChanged, () => End(), () => End(startNext));
        _feed = new NoticeFeed(Notify);
        _next = new Timer(_ => Post(FollowPads));
    }

    protected abstract bool HasTray { get; }

    /// <summary>Tray icon tooltip.</summary>
    protected abstract string Tip { set; }

    /// <summary>Runs the action on the tray icon thread, in order.</summary>
    protected abstract void Post(Action work);

    /// <summary>Stops accepting work. Called on the tray icon thread.</summary>
    protected abstract void StopLoop();

    /// <summary>Hands a notification to the desktop.</summary>
    /// <returns>True if handled, because the user does not want to be disturbed.</returns>
    protected abstract Task<bool> Archive(Notice notice, PadSkin skin);

    /// <summary>Passes what is already known to a new window process.</summary>
    protected virtual void ConfigureWindow(ProcessStartInfo window)
    {
    }

    /// <summary>Allows the window process to take the foreground, because the user asked for it.</summary>
    protected virtual void AllowForeground()
    {
    }

    /// <param name="inTray">Without a window.</param>
    protected void Start(bool inTray)
    {
        Host.Start();
        if (!inTray)
        {
            // Starts first, because it takes longer than connecting the controllers.
            Show(null);
        }

        AppServices.Updates.Found += version => Post(() => _feed.ShowUpdate(version));
        AppServices.Devices.ConnectionsChanged += () => Post(() =>
        {
            if (AppServices.Settings.Settings.NotifyConnection && !Host.IsSeen)
            {
                // A notification is likely to follow, and its process takes a third of a second to start. Start it
                // early, it exits soon if not needed.
                Host.Notify(new(EventKind.Prepare));
            }

            FollowPads();
        });
        AppServices.MuteToggled += () => Post(FollowPads);
        AppServices.Start();
        Post(FollowPads);
    }

    /// <summary>Call every <see cref="StepMs"/>.</summary>
    protected void Step()
    {
        FollowLanguage();
        Tip = TrayMenu.Tip();
    }

    // Checks for new notifications. Runs often while a controller is connected, because some respond to user actions.
    private void FollowPads()
    {
        try
        {
            _feed.Step(Host.IsSeen);
        }
        finally
        {
            _next.Change(AppServices.Devices.Devices.Count > 0 ? QuickStepMs : StepMs, Timeout.Infinite);
        }
    }

    protected static void Try(Action work)
    {
        try
        {
            work();
        }
        catch (Exception ex)
        {
            ErrorLog.Once("In the background", ex);
        }
    }

    // The language can be changed in the window at any time.
    private void FollowLanguage()
    {
        var wanted = AppServices.Settings.Settings.Language;
        if (wanted == _language) return;

        _language = wanted;
        Loc.Set(wanted);
    }

    protected List<TrayMenuItem?> CreateMenu() =>
        TrayMenu.Create(Show, () => Host.NotifyIfOpen(new(EventKind.Reload)), () => End());

    /// <param name="page">Null for the last page.</param>
    protected void Show(string? page)
    {
        AllowForeground();
        Host.Notify(new(EventKind.Show, page));
    }

    /// <param name="x">Position of the icon in pixels, null if unknown.</param>
    protected void ShowPopup(int? x, int? y)
    {
        AllowForeground();
        Host.Notify(new(EventKind.Popup, X: x, Y: y));
    }

    private void Launch(bool isSeen, int number)
    {
        try
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!) { ArgumentList = { WindowArgument } };
            if (!isSeen)
            {
                start.ArgumentList.Add(HiddenArgument);
            }

            ConfigureWindow(start);
            var window = new Process { StartInfo = start, EnableRaisingEvents = true };
            _window = window;
            window.Exited += (_, _) => Host.OnLaunchEnded(number);
            window.Start();
        }
        catch (Exception ex)
        {
            _window = null;
            ErrorLog.Once("Starting the window", ex);
        }
    }

    private async void Notify(Notice notice)
    {
        try
        {
            var skin = _feed.GetPad(notice).Skin;
            if (!await Archive(notice, skin))
            {
                Host.Notify(new(EventKind.Notice, Notice: notice, Skin: skin));
            }
        }
        catch (Exception ex)
        {
            // Not essential.
            ErrorLog.Once("Notification", ex);
        }
    }

    /// <param name="last">See <see cref="Last"/>.</param>
    protected void End(Action? last = null) => Post(() =>
    {
        Last = last;
        StopLoop();
    });

    /// <summary>
    /// Closes the window process first: it may hold unsaved settings, and an installer can only replace the app once
    /// both processes have exited.
    /// </summary>
    public virtual void Dispose()
    {
        _next.Dispose();
        Host.EndWindow().Wait();
        Try(() => _window?.WaitForExit(LongestEndMs));
        Host.Dispose();
        // Saves the settings and releases the controllers.
        AppServices.Stop();
    }
}
