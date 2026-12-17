// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Dualsmith.Platform;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace Dualsmith.Shell;

/// <summary>Window functions provided by Windows.</summary>
internal sealed class WindowFrame
{
    private readonly AppWindow _window;

    public IntPtr Handle { get; }

    /// <param name="icon">Absolute path, because the current directory differs when started by Windows.</param>
    /// <param name="title">Title bar content, which is also the drag area.</param>
    public WindowFrame(Window window, string icon, UIElement title)
    {
        window.ExtendsContentIntoTitleBar = true;
        window.SetTitleBar(title);
        _window = window.AppWindow;
        _window.SetIcon(icon);
        Handle = WinRT.Interop.WindowNative.GetWindowHandle(window);
        MicrosoftStore.Attach(Handle, work => window.DispatcherQueue.TryEnqueue(() => work()));
    }

    public bool IsMinimized => IsIconic(Handle);
    public bool IsInFront => GetForegroundWindow() == Handle;

    /// <summary>Theme of the title bar buttons, which are drawn by Windows.</summary>
    public ElementTheme Theme
    {
        set => _window.TitleBar.PreferredTheme = value switch
        {
            ElementTheme.Light => TitleBarTheme.Light,
            ElementTheme.Dark => TitleBarTheme.Dark,
            _ => TitleBarTheme.UseDefaultAppMode,
        };
    }

    public void Hide() => _window.Hide();

    public void Minimize() => (_window.Presenter as OverlappedPresenter)?.Minimize();

    public void EndMinimized()
    {
        if (_window.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } p)
        {
            p.Restore();
        }
    }

    /// <summary>
    /// Call before <see cref="BringToFront"/> after a controller button was pressed. Windows does not treat it as user
    /// input and would refuse to change the foreground window.
    /// </summary>
    public static void ClaimForeground() => WindowsInput.Nothing();

    /// <summary>Must be the last call, after everything has been saved and released.</summary>
    public static void EndApp() => Environment.Exit(0);

    public void BringToFront() => SetForegroundWindow(Handle);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
}
