// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Dualsmith.Controls;
using Dualsmith.Platform;
using Microsoft.UI.Windowing;

namespace Dualsmith.Shell;

/// <summary>Window functions provided by the desktop.</summary>
internal sealed partial class WindowFrame
{
    private readonly Window _window;

    public IntPtr Handle { get; }

    /// <param name="icon">Not used, Uno takes the one from Package.appxmanifest.</param>
    /// <param name="title">Not used, the desktop draws its own title bar.</param>
    public WindowFrame(Window window, string icon, FrameworkElement title)
    {
        _window = window;
        title.Visibility = Visibility.Collapsed;
        Handle = WindowBackdrop.GetHandle(window);
    }

    private OverlappedPresenter? Presenter => _window.AppWindow.Presenter as OverlappedPresenter;

    /// <summary>Pixels per logical pixel.</summary>
    public double Scale => _window.Content?.XamlRoot?.RasterizationScale ?? 1;

    /// <summary>Tracked separately, since Uno is not notified when the desktop minimises the window.</summary>
    public bool IsMinimized => X11.IsMinimized(Handle);
    public bool IsInFront => FrontWindow.Is(Handle);

    /// <summary>Not needed, the desktop draws the title bar.</summary>
    public ElementTheme Theme
    {
        set => ArrangeText(value);
    }

    /// <summary>Compensates for light text looking thinner than dark text, see <see cref="TextFonts"/>.</summary>
    public static void ArrangeText(ElementTheme theme) => TextFonts.IsOnDark =
        theme == ElementTheme.Dark || (theme == ElementTheme.Default && !DesktopLook.IsLight);

    public void Hide() => X11.Hide(Handle);

    public void Minimize() => Presenter?.Minimize();

    public void EndMinimized()
    {
        if (IsMinimized)
        {
            Presenter?.Restore();
        }
    }

    /// <summary>Only needed on Windows.</summary>
    public static void ClaimForeground()
    {
    }

    public void BringToFront() => X11.Show(Handle);

    /// <summary>
    /// Exits immediately after everything was saved. A regular exit lets Uno destroy its Vulkan device while the
    /// graphics driver shuts down, which crashes with NVIDIA.
    /// </summary>
    public static void EndApp() => EndNow(0);

    [LibraryImport("libc", EntryPoint = "_exit")]
    private static partial void EndNow(int code);
}
