// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.Background;
using Dualsmith.Platform;
using Dualsmith.Shell;
using Microsoft.UI.Dispatching;

namespace Dualsmith;

public partial class App : Application
{
    // Keeps the registration alive.
    private PosixSignalRegistration? _asksToEnd;

    /// <summary>Null until opened by the user.</summary>
    public static MainWindow? Window { get; private set; }

    /// <summary>All windows of this process. Created before anything is shown.</summary>
    internal static Screens Screens { get; private set; } = null!;

    public App()
    {
        InitializeComponent();
        FeatureConfiguration.Font.DefaultTextFontFamily = "ms-appx:///Assets/Fonts/Geist.ttc#Dualsmith Geist";
        FeatureConfiguration.Font.SymbolsFont = "ms-appx:///Assets/Icons.ttf#Dualsmith Icons";
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("ms-appx:///Styles/Gaps.xaml") });
        DesktopLook.ApplyAccent(Resources, Program.GetValue(Program.AccentArgument));
        Logged.WatchUnhandled();
        UnhandledException += (_, e) => Log(e.Exception);
    }

    /// <summary>Applies the configured theme to a window.</summary>
    internal static void ApplyTheme(FrameworkElement root) => root.RequestedTheme = Theme;

    private static ElementTheme Theme =>
        Enum.TryParse<ElementTheme>(AppServices.Settings.Settings.Theme, out var theme) ? theme : ElementTheme.Default;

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
        WindowFrame.ArrangeText(Theme);
        Screens = new Screens(queue);

        if (!Program.IsHidden)
        {
            // Do not wait for the background process.
            EnsureWindow().ShowFirst();
        }

        Screens.Start();
        _asksToEnd = PosixSignalRegistration.Create(PosixSignal.SIGTERM, signal =>
        {
            signal.Cancel = true;
            queue.Post(Screens.ExitWindow);
        });
    }

    internal static MainWindow EnsureWindow() => Window ??= new MainWindow();

    /// <summary>Restarts the app through the background process, for settings that only apply at startup.</summary>
    public static void Restart() => WindowSide.Current!.Link.SendOrder(new(OrderKind.Restart));

    /// <summary>Exits even if closing the window normally hides it.</summary>
    public static void Quit() => Screens.Quit();
}
