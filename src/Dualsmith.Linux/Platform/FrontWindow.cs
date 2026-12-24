// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;

namespace Dualsmith.Platform;

/// <summary>
/// Tracks the active window. Uno only notices that a window has lost focus when the pointer is over it.
/// </summary>
internal static partial class FrontWindow
{
    private const string Library = "libX11.so.6";

    private static IntPtr _now;
    private static volatile int _process;

    /// <summary>Raised on a dedicated thread.</summary>
    public static event Action? Changed;

    public static bool Is(IntPtr window) => Volatile.Read(ref _now) == window;

    /// <summary>Process of the window, 0 if unknown, for example for native Wayland windows.</summary>
    public static int Process => _process;

    static FrontWindow()
    {
        // Separate connection, because the thread blocks on it.
        var display = X11.Open();
        if (display == 0) return;

        _now = X11.GetActiveWindow(display);
        _process = X11.GetProcess(display, _now);
        new Thread(() => WatchActiveWindow(display)) { IsBackground = true, Name = "Front window" }.Start();
    }

    private static void WatchActiveWindow(IntPtr display)
    {
        const nint propertyChanges = 1 << 22;
        const int propertyChanged = 28;
        var wanted = X11.Atom("_NET_ACTIVE_WINDOW");
        XSelectInput(display, XDefaultRootWindow(display), propertyChanges);

        while (true)
        {
            XNextEvent(display, out var e);
            if (e.Type != propertyChanged || e.Property != wanted) continue;

            var now = X11.GetActiveWindow(display);
            if (now == _now) continue;

            Volatile.Write(ref _now, now);
            _process = X11.GetProcess(display, now);
            Changed?.Invoke();
        }
    }

    // XPropertyEvent, padded to the size of the XEvent union.
    [StructLayout(LayoutKind.Sequential, Size = 24 * 8)]
    private struct PropertyEvent
    {
        public int Type;
        public nuint Serial;
        public int IsSent;
        public IntPtr Display, Window, Property;
    }

    [LibraryImport(Library)]
    private static partial IntPtr XDefaultRootWindow(IntPtr display);

    [LibraryImport(Library)]
    private static partial int XSelectInput(IntPtr display, IntPtr window, nint mask);

    [LibraryImport(Library)]
    private static partial int XNextEvent(IntPtr display, out PropertyEvent e);
}
