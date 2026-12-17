// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Drawing;
using System.Runtime.InteropServices;

namespace Dualsmith.Tray;

/// <summary>
/// Style of the popup and notification windows: no frame, with rounded corners and a shadow drawn by Windows. Also
/// places a window directly behind the taskbar, so that it can slide out, or above a game.
/// </summary>
internal static class PopupFrame
{
    private readonly record struct Edges(int Left, int Top, int Right, int Bottom);

    private delegate IntPtr SubclassProc(IntPtr window, uint message, IntPtr w, IntPtr l, IntPtr id, IntPtr data);

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(
        IntPtr window, int attribute, ref uint value, int size);

    [DllImport("comctl32.dll")] private static extern bool SetWindowSubclass(
        IntPtr window, SubclassProc proc, IntPtr id, IntPtr data);

    [DllImport("comctl32.dll")] private static extern IntPtr DefSubclassProc(
        IntPtr window, uint message, IntPtr w, IntPtr l);

    [DllImport("user32.dll")] private static extern bool SetWindowPos(
        IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();

    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Edges edges);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowW(
        string name, string? title);

    [DllImport("user32.dll")] private static extern int GetWindowLongW(IntPtr window, int index);

    [DllImport("user32.dll")] private static extern int SetWindowLongW(IntPtr window, int index, int value);

    /// <summary>
    /// Window style without a title bar, taskbar button or Alt+Tab entry. WS_POPUP, WS_BORDER, WS_EX_...
    /// </summary>
    public const uint Popup = 0x80000000, Border = 0x00800000, ToolWindow = 0x80;

    private const int Style = -16, ExtendedStyle = -20, IsTopMost = 8, TopMost = -1;
    private const uint NoSize = 1, NoMove = 2, NoOrder = 4, NoActivate = 0x10, FrameChanged = 0x20;

    // Keeps the delegate alive.
    private static readonly SubclassProc Proc = OnMessage;

    /// <summary>
    /// Applies the popup style. OverlappedPresenter would take about 0.2 seconds, because it also creates the title bar
    /// buttons.
    /// </summary>
    public static void SetPopupType(IntPtr window)
    {
        SetWindowLongW(window, Style, unchecked((int)(Popup | Border)));
        SetWindowLongW(window, ExtendedStyle, GetWindowLongW(window, ExtendedStyle) | (int)ToolWindow);
    }

    public static void Apply(IntPtr window)
    {
        uint round = 2;
        DwmSetWindowAttribute(window, 33, ref round, 4);
        SetWindowSubclass(window, Proc, 2, IntPtr.Zero);
        SetWindowPos(window, IntPtr.Zero, 0, 0, 0, 0, NoSize | NoMove | NoOrder | NoActivate | FrameChanged);
    }

    private static IntPtr OnMessage(IntPtr window, uint message, IntPtr w, IntPtr l, IntPtr id, IntPtr data) =>
        message switch
    {
        // WM_NCCALCSIZE: no frame.
        0x83 when w != 0 => 0,
        // WM_NCACTIVATE: do not draw the frame when the focus changes.
        0x86 => DefSubclassProc(window, message, w, -1),
        _ => DefSubclassProc(window, message, w, l),
    };

    /// <summary>A fullscreen app covers this screen, including the taskbar.</summary>
    public static bool IsCovered(Rectangle screen)
    {
        var front = GetForegroundWindow();
        if (front == 0 || !GetWindowRect(front, out var e)) return false;

        // The desktop fills the screen too, but does not cover the taskbar.
        GetWindowThreadProcessId(front, out var process);
        GetWindowThreadProcessId(GetShellWindow(), out var shell);

        return process != shell
            && e.Left <= screen.Left && e.Top <= screen.Top && e.Right >= screen.Right && e.Bottom >= screen.Bottom;
    }

    private static bool IsOnTop(IntPtr window) => (GetWindowLongW(window, ExtendedStyle) & IsTopMost) != 0;

    public static void MoveToFront(IntPtr window, int x, int y)
    {
        SetWindowPos(window, TopMost, x, y, 0, 0, NoSize | NoActivate);
    }

    public static void MoveBehindTaskbar(IntPtr window, int x, int y)
    {
        var taskbar = FindWindowW("Shell_TrayWnd", null);
        if (taskbar != 0 && !IsOnTop(taskbar))
        {
            // Windows lowers the taskbar while a fullscreen app is active, but this window must stay on top.
            MoveToFront(window, x, y);
            return;
        }

        SetWindowPos(window, taskbar, x, y, 0, 0, NoSize | NoActivate | (taskbar == IntPtr.Zero ? NoOrder : 0));
    }
}
