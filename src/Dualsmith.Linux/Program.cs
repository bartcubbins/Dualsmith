// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Runtime.InteropServices;
using Dualsmith.Controls.Pad3D;
using Dualsmith.Core;
using Dualsmith.Core.Background;
using Dualsmith.Core.Settings;
using Dualsmith.Platform;
using Uno.UI.Hosting;

namespace Dualsmith;

internal static class Program
{
    /// <summary>Passed from the background process, see <see cref="GetValue"/>.</summary>
    public const string AccentArgument = "--accent=", DrawingArgument = "--drawing=", Slow = "slow", Fast = "fast";

    private static string[] _arguments = [];

    private static readonly TimeSpan LongestConnecting = TimeSpan.FromSeconds(10);

    /// <summary>This process only shows the popup or a notification.</summary>
    public static bool IsHidden { get; private set; }

    public static SingleInstance Single { get; } = new(SettingsStore.UsualFolder);

    [STAThread]
    private static void Main(string[] arguments)
    {
        if (!OperatingSystem.IsLinux())
        {
            Console.Error.WriteLine("This is the app for Linux. On Windows start Dualsmith.Windows or use WSL.");
            return;
        }

        _arguments = arguments;
        ErrorLog.Initialize();

        if (arguments.Contains(BackgroundProcess.WindowArgument))
        {
            IsHidden = arguments.Contains(BackgroundProcess.HiddenArgument);
            ShowWindow();
            return;
        }

        var isAutostarted = arguments.Contains(Autostart.Argument);
        using var single = Single;
        if (!single.TryAcquire(showOther: !isAutostarted)) return;

        Journal.Note($"Started {Updates.Current}{(isAutostarted ? " with the desktop" : "")}, "
            + RuntimeInformation.OSDescription.Trim());
        Autostart.Renew();
        BackgroundApp.Run(isAutostarted && AppServices.Settings.Settings.StartInTray);
    }

    /// <returns>Null if not specified.</returns>
    public static string? GetValue(string argument) =>
        _arguments.FirstOrDefault(a => a.StartsWith(argument, StringComparison.Ordinal))?[argument.Length..];

    private static void ShowWindow()
    {
        try
        {
            using var hurry = new CancellationTokenSource(LongestConnecting);
            var path = Path.Combine(SettingsStore.UsualFolder, Link.Socket);
            WindowSide.Create(Task.Run(() => PadLink.Connect(path, hurry.Token)).GetAwaiter().GetResult());
        }
        catch (Exception ex)
        {
            // The other process has exited or is outdated.
            ErrorLog.Write(ex, "Connecting the window");
            return;
        }

        UnoPlatformHostBuilder.Create()
            .App(() => new App())
            .FontProvider(new TextFonts())
            .UseX11(ChooseDrawing)
            .Build()
            .Run();
    }

    // Uno renders with Vulkan or OpenGL. Without a GPU, as in WSL, these are emulated and keep every CPU core busy. The
    // software renderer is several times cheaper then, and its text looks the same as on Windows.
    private static void ChooseDrawing(X11HostBuilder x11)
    {
        x11.RenderFrameRate(60);
        var known = GetValue(DrawingArgument);
        var isSlow = known == null ? OffscreenGl.IsSlow() : known == Slow;
        if (known == null)
        {
            // Used for the next start.
            WindowSide.Current!.Link.SendOrder(new(OrderKind.Drawing, Value: isSlow ? 1 : 0));
        }

        if (isSlow)
        {
            x11.ForceRenderingBackend(X11RenderingBackend.Software);
        }
    }

    /// <summary>Starts the next process after this one has released everything.</summary>
    public static void StartNext()
    {
        // Otherwise the new instance would only activate this one.
        Single.Dispose();
        using var next = Process.Start(new ProcessStartInfo(Autostart.Program));
    }
}
