// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Content;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;

namespace Dualsmith.Tray;

/// <summary>
/// Topmost window with XAML content that never takes focus. <para> Does not use <see cref="Window"/>, because that
/// becomes topmost only after it was created, which Windows denies to background processes. A window created as topmost
/// is allowed. </para>
/// </summary>
internal sealed class TopWindow
{
    // WS_EX_...
    private const uint TopMost = 0x8, NoSurface = 0x00200000, NoActivate = 0x08000000;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateWindowExW(
        uint moreStyles, string type, string? title, uint styles, int x, int y, int width, int height,
        IntPtr owner, IntPtr menu, IntPtr module, IntPtr parameter);

    public IntPtr Handle { get; }

    public AppWindow AppWindow { get; }

    /// <summary>Hosts the XAML content in the window.</summary>
    public DesktopWindowXamlSource Source { get; } = new();

    public TopWindow(string title, UIElement content)
    {
        // Without a redirection surface, only the content and the backdrop are visible.
        Handle = CreateWindowExW(
            TopMost | PopupFrame.ToolWindow | NoSurface | NoActivate, "Static", title,
            PopupFrame.Popup | PopupFrame.Border, 0, 0, 0, 0,
            IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        PopupFrame.Apply(Handle);

        var id = Win32Interop.GetWindowIdFromWindow(Handle);
        AppWindow = AppWindow.GetFromWindowId(id);
        Source.Initialize(id);
        Source.SiteBridge.ResizePolicy = ContentSizePolicy.ResizeContentToParentWindow;
        Source.Content = content;
    }
}
