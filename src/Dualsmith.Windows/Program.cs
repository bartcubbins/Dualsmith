// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Runtime.InteropServices;
using Dualsmith.Core;
using Dualsmith.Core.Background;
using Dualsmith.Core.Settings;
using Dualsmith.Platform;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
#if BOOTSTRAP
using Microsoft.Windows.ApplicationModel.DynamicDependency;
#endif

namespace Dualsmith;

internal static class Program
{
    // ASFW_ANY
    private const int Anybody = -1;

    private static readonly TimeSpan LongestConnecting = TimeSpan.FromSeconds(10);
    private static readonly SingleInstance Single = new(SettingsStore.CustomFolder);

    /// <summary>This process only shows the popup or a notification.</summary>
    public static bool IsHidden { get; private set; }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int process);

    [STAThread]
    private static void Main(string[] arguments)
    {
        ErrorLog.Initialize();
        if (arguments.Contains(HiddenPads.RevealArgument))
        {
            HiddenPads.OfThisApp().RevealAll();
            return;
        }

        if (arguments.Contains(BackgroundProcess.WindowArgument))
        {
            IsHidden = arguments.Contains(BackgroundProcess.HiddenArgument);
            StartCompanion();
            ShowWindow();
            return;
        }

        var isAutostarted = arguments.Contains(Autostart.Argument) || StorePackage.IsAutostarted;
        if (!isAutostarted)
        {
            AllowForeground();
        }

        using var single = Single;
        if (!single.TryAcquire(show: !isAutostarted, TimeSpan.FromSeconds(1))) return;

        Journal.Note($"Started {Updates.Current}{(isAutostarted ? " with Windows" : "")}, "
            + RuntimeInformation.OSDescription.Trim());
        Task.Run(AppSetup.CleanUp);
        BackgroundApp.Run(
            single, isAutostarted && AppServices.Settings.Settings.StartInTray, GetValue(arguments, CompanionArgument));
    }

    /// <summary>
    /// Allows the window process to come to the foreground after user input. Windows only permits this for a short
    /// time.
    /// </summary>
    public static void AllowForeground() => AllowSetForegroundWindow(Anybody);

    /// <summary>Starts the next process after this one has released everything.</summary>
    public static void StartNext()
    {
        // Otherwise the new instance would only activate this one.
        Single.Dispose();
        using var next = Process.Start(new ProcessStartInfo(Environment.ProcessPath!));
    }

    private static void ShowWindow()
    {
        // Connect while Windows is loading the library.
        var connecting = Task.Run(Connect);
        if (!FindLibrary()) return;

        try
        {
            WindowSide.Create(connecting.GetAwaiter().GetResult());
        }
        catch (Exception ex)
        {
            // The other process has exited or is outdated.
            ErrorLog.Write(ex, "Connecting the window");
            return;
        }

        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(start =>
        {
            SynchronizationContext.SetSynchronizationContext(
                new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new App();
        });
    }

    private static async Task<PadLink> Connect()
    {
        using var hurry = new CancellationTokenSource(LongestConnecting);
        return await PadLink.Connect(Path.Combine(SettingsStore.UsualFolder, Link.Socket), hurry.Token);
    }

    // Loads the installed Windows App Runtime. Only this process needs it, but the default bootstrapper would load it
    // into both. Returns false if it is missing. Windows has shown a download prompt in this case.
    private static bool FindLibrary()
    {
#if BOOTSTRAP
        return Bootstrap.TryInitialize(
            Microsoft.WindowsAppSDK.Release.MajorMinor,
            Microsoft.WindowsAppSDK.Release.VersionTag,
            new PackageVersion(Microsoft.WindowsAppSDK.Runtime.Version.UInt64),
            Bootstrap.InitializeOptions.OnNoMatch_ShowUI,
            out _);
#else
        // Part of the package or next to the app.
        return true;
#endif
    }

    // Followed by the process id of the window.
    private const string CompanionArgument = "--companion=";

    // Visual Studio only debugs the process that it starts, and its XAML tools need the window. So the window process
    // is started first and launches the background process.
    [Conditional("DEBUG")]
    private static void StartCompanion()
    {
        if (!Debugger.IsAttached) return;

        string[] arguments = [Autostart.Argument, $"{CompanionArgument}{Environment.ProcessId}"];
        using var other = Process.Start(Environment.ProcessPath!, arguments);
    }

    private static int? GetValue(string[] arguments, string name) =>
        arguments.FirstOrDefault(a => a.StartsWith(name, StringComparison.Ordinal)) is { } found
            && int.TryParse(found[name.Length..], out var value)
            ? value
            : null;
}
