// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.Background;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Dualsmith;

/// <summary>The window process, see <see cref="Program"/>.</summary>
public partial class App : Application
{
    /// <summary>Null until opened by the user.</summary>
    public static MainWindow? Window { get; private set; }

    /// <summary>All windows of this process. Created before anything is shown.</summary>
    internal static Screens Screens { get; private set; } = null!;

    public App()
    {
        InitializeComponent();
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
        Logged.WatchUnhandled();
        UnhandledException += (_, e) => ErrorLog.Write(e.Exception);
    }

    /// <summary>Applies the configured theme to a window.</summary>
    internal static void ApplyTheme(FrameworkElement root) =>
        root.RequestedTheme = Enum.TryParse<ElementTheme>(AppServices.Settings.Settings.Theme, out var theme)
            ? theme
            : ElementTheme.Default;

    internal static void Log(Exception? ex) => ErrorLog.Write(ex);

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        MemoryCleanup.DelayCollection();
        // Load the model in the background, the view reports errors.
        if (!AppServices.Settings.Settings.SimpleMode)
        {
            _ = Pad3DView.Preload();
        }

        var queue = DispatcherQueue.GetForCurrentThread();
        MemoryCleanup.CollectSoon(queue);
        Stills.Start(queue);
        Loc.Set(AppServices.Settings.Settings.Language);
        Screens = new Screens(queue);

        if (!Program.IsHidden)
        {
            // Do not wait for the background process.
            EnsureWindow().ShowFirst();
        }

        Screens.Start();
    }

    /// <summary>
    /// Created on demand. If another window is created first, XAML Live Preview in Visual Studio does not work.
    /// </summary>
    internal static MainWindow EnsureWindow() => Window ??= new MainWindow();

    /// <summary>Restarts the app through the background process, for settings that only apply at startup.</summary>
    public static void Restart() => WindowSide.Current!.Link.SendOrder(new(OrderKind.Restart));

    /// <summary>Exits even if closing the window normally hides it.</summary>
    public static void Quit() => Screens.Quit();
}
