// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Drawing;
using System.Runtime.InteropServices;

namespace Dualsmith.Platform;

/// <summary>
/// X11 functions that Uno does not provide. On Wayland this works for XWayland windows, which includes this app and
/// most games.
/// </summary>
internal static partial class X11
{
    private const string Library = "libX11.so.6";
    private const string BlurProperty = "_KDE_NET_WM_BLUR_BEHIND_REGION";
    private const int Success = 0, AnyType = 0, Max = 64;

    private static readonly IntPtr Display = Open();
    private static readonly IntPtr Root = Display == 0 ? 0 : XDefaultRootWindow(Display);

    /// <summary>Returns 0 if there is no display.</summary>
    public static unsafe IntPtr Open()
    {
        try
        {
            // A window may close while it is being queried. By default Xlib would then terminate the process.
            XSetErrorHandler(&Ignore);
            return XOpenDisplay(null);
        }
        catch (DllNotFoundException)
        {
            return 0;
        }
    }

    [UnmanagedCallersOnly]
    private static int Ignore(IntPtr display, IntPtr error) => 0;

    [LibraryImport(Library)]
    private static unsafe partial IntPtr XSetErrorHandler(delegate* unmanaged<IntPtr, IntPtr, int> handler);

    public static bool IsWayland => Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 };

    /// <summary>
    /// Pointer position in pixels. Null if unavailable: Wayland only reports it over the app's own windows.
    /// </summary>
    public static Point? Pointer =>
        Display != 0
            && !IsWayland
            && XQueryPointer(Display, Root, out _, out _, out var x, out var y, out _, out _, out _)
            ? new Point(x, y)
            : null;

    /// <param name="Free">Work area without panels.</param>
    public readonly record struct Monitor(Rectangle All, Rectangle Free);

    /// <summary>In pixels, primary monitor first.</summary>
    public static List<Monitor> Monitors
    {
        get
        {
            if (Display == 0) return [];

            var free = ReadProperty(Display, Root, "_NET_WORKAREA") is [var x, var y, var width, var height, ..]
                ? new Rectangle((int)x, (int)y, (int)width, (int)height)
                : Rectangle.Empty;
            return
            [
                .. GetMonitors(Display).OrderByDescending(m => m.IsPrimary).Select(m => new Monitor(
                    m.Area, free.IntersectsWith(m.Area) ? Rectangle.Intersect(free, m.Area) : m.Area))
            ];
        }
    }

    /// <summary>Monitor containing the centre of the rectangle, or the primary one.</summary>
    public static Monitor GetMonitor(Rectangle place)
    {
        var all = Monitors;
        var middle = new Point(place.X + place.Width / 2, place.Y + place.Height / 2);
        var found = all.Find(m => m.All.Contains(middle));
        return found == default ? all.FirstOrDefault() : found;
    }

    private static unsafe List<(Rectangle Area, bool IsPrimary)> GetMonitors(IntPtr display)
    {
        var all = XRRGetMonitors(display, XDefaultRootWindow(display), true, out var count);
        if (all == null) return [];

        List<(Rectangle, bool)> monitors = [];
        for (var i = 0; i < count; i++)
        {
            monitors.Add((new Rectangle(all[i].X, all[i].Y, all[i].Width, all[i].Height), all[i].IsPrimary != 0));
        }

        XRRFreeMonitors(all);
        return monitors;
    }

    /// <summary>Active window, 0 if there is none.</summary>
    public static IntPtr GetActiveWindow(IntPtr display) =>
        ReadProperty(display, XDefaultRootWindow(display), "_NET_ACTIVE_WINDOW") is [var window, ..] ? window : 0;

    /// <summary>Process id as reported by the window, 0 if unknown.</summary>
    public static int GetProcess(IntPtr display, IntPtr window) =>
        window != 0 && ReadProperty(display, window, "_NET_WM_PID") is [var process, ..] ? (int)process : 0;

    /// <summary>Monitor of the active window, or the first one. Empty if there is none.</summary>
    /// <param name="display">Connection to use, because the default one belongs to the UI thread.</param>
    public static Rectangle FrontMonitor(IntPtr display)
    {
        var all = GetMonitors(display);
        var place = GetPlace(display, GetActiveWindow(display));
        var middle = new Point(place.X + place.Width / 2, place.Y + place.Height / 2);
        var found = place.IsEmpty ? default : all.Find(m => m.Area.Contains(middle));

        return found == default ? all.FirstOrDefault().Area : found.Area;
    }

    /// <summary>Position without decorations. Empty if the window is gone.</summary>
    public static Rectangle GetPlace(IntPtr window) => Display == 0 ? default : GetPlace(Display, window);

    private static Rectangle GetPlace(IntPtr display, IntPtr window) =>
        window != 0
            && XGetGeometry(display, window, out _, out _, out _, out var width, out var height, out _, out _) != 0
            && XTranslateCoordinates(
                display, window, XDefaultRootWindow(display), 0, 0, out var x, out var y, out _) != 0
            ? new Rectangle(x, y, (int)width, (int)height)
            : default;

    public static void Resize(IntPtr window, Size size)
    {
        if (Display == 0) return;

        XResizeWindow(Display, window, (uint)size.Width, (uint)size.Height);
        XFlush(Display);
    }

    public static void MoveAndResize(IntPtr window, Rectangle place)
    {
        if (Display == 0) return;

        XMoveResizeWindow(Display, window, place.X, place.Y, (uint)place.Width, (uint)place.Height);
        XFlush(Display);
    }

    /// <summary>Sets the initial position, which must be done before the window is shown.</summary>
    public static void RequestPosition(IntPtr window, Point place)
    {
        if (Display == 0) return;

        const nint chosenByUser = 1;
        XGetWMNormalHints(Display, window, out var hints, out _);
        hints.Flags |= chosenByUser;
        XSetWMNormalHints(Display, window, hints);
        XMoveWindow(Display, window, place.X, place.Y);
        XFlush(Display);
    }

    /// <summary>
    /// Requests normal decorations. Uno sets "all" plus every single flag, which Weston (used by WSL) interprets as
    /// "all except these".
    /// </summary>
    public static unsafe void RequestDecorations(IntPtr window)
    {
        if (Display == 0) return;

        const int bits = 32, replace = 0;
        const nint functionsAndDecorations = 3, all = 1;
        var hints = Atom("_MOTIF_WM_HINTS");
        IntPtr* values = stackalloc IntPtr[] { functionsAndDecorations, all, all, 0, 0 };
        XChangeProperty(Display, window, hints, hints, bits, replace, values, 5);
        XFlush(Display);
    }

    public static bool IsShown(IntPtr window)
    {
        const int viewable = 2;
        return Display != 0
            && XGetWindowAttributes(Display, window, out var now) != 0
            && now.MapState == viewable;
    }

    public static bool IsMinimized(IntPtr window)
    {
        const nint iconic = 3;
        return Display != 0 && ReadProperty(Display, window, "WM_STATE") is [iconic, ..];
    }

    public static void Hide(IntPtr window)
    {
        if (Display == 0) return;

        XWithdrawWindow(Display, window, XDefaultScreen(Display));
        XFlush(Display);
    }

    public static unsafe void Show(IntPtr window, bool takesFocus = true)
    {
        if (Display == 0) return;

        XMapRaised(Display, window);
        if (!takesFocus)
        {
            XFlush(Display);
            return;
        }

        const int clientMessage = 33, bits = 32, fromUser = 2;
        const nint toDesktop = 1 << 19 | 1 << 20;
        var message = new ClientMessage
        {
            Type = clientMessage,
            Window = window,
            MessageType = Atom("_NET_ACTIVE_WINDOW"),
            Format = bits
        };
        // Source indication: only pagers may do this at any time.
        message.Data[0] = fromUser;
        XSendEvent(Display, Root, false, toDesktop, &message);
        XFlush(Display);
    }

    /// <summary>
    /// Makes the window a popup: on top and not in the taskbar. Must be repeated before each show, as window managers
    /// reset it.
    /// </summary>
    public static unsafe void SetPopupType(IntPtr window)
    {
        if (Display == 0) return;

        SetAtoms(window, "_NET_WM_STATE",
            "_NET_WM_STATE_ABOVE", "_NET_WM_STATE_SKIP_TASKBAR", "_NET_WM_STATE_SKIP_PAGER");
        XFlush(Display);
    }

    private static unsafe void SetAtoms(IntPtr window, string property, params string[] names)
    {
        const int atoms = 4, bits = 32, replace = 0;
        IntPtr[] values = [.. names.Select(Atom)];
        fixed (IntPtr* data = values)
        {
            XChangeProperty(Display, window, Atom(property), atoms, bits, replace, data, values.Length);
        }
    }

    /// <summary>
    /// Creates an override-redirect window that stays on top of fullscreen games and never takes focus. A window
    /// manager would place it below them. Call before the window is first shown.
    /// </summary>
    public static unsafe void SetNotificationType(IntPtr window)
    {
        if (Display == 0) return;

        SetAtoms(window, "_NET_WM_WINDOW_TYPE", "_NET_WM_WINDOW_TYPE_NOTIFICATION");
        const nuint overrideRedirect = 1 << 9;
        var changes = new WindowAttributes { OverrideRedirect = 1 };
        XChangeWindowAttributes(Display, window, overrideRedirect, &changes);
        XFlush(Display);
    }

    /// <summary>Raises an override-redirect window.</summary>
    public static void Raise(IntPtr window)
    {
        if (Display == 0) return;

        XRaiseWindow(Display, window);
        XFlush(Display);
    }

    /// <summary>A compositor is running, which is required for transparency.</summary>
    public static bool CanSeeThrough => Display != 0 && XGetSelectionOwner(Display, Atom("_NET_WM_CM_S0")) != 0;

    /// <summary>KWin announces blur support with a property of the root window.</summary>
    public static unsafe bool CanBlur
    {
        get
        {
            if (Display == 0) return false;

            var result = XGetWindowProperty(
                Display, Root, Atom(BlurProperty), 0, 0, false, AnyType, out var type, out _, out _, out _,
                out var data);
            if (data != null)
            {
                XFree(data);
            }

            return result == Success && type != 0;
        }
    }

    /// <summary>Requests blur behind parts of the window.</summary>
    public static unsafe void Blur(IntPtr window, Rectangle[] parts)
    {
        if (Display == 0) return;

        if (parts.Length == 0)
        {
            // An empty value would mean the whole window.
            XDeleteProperty(Display, window, Atom(BlurProperty));
        }
        else
        {
            const int cardinals = 6, bits = 32, replace = 0;
            IntPtr[] numbers = [.. parts.SelectMany(r => new IntPtr[] { r.X, r.Y, r.Width, r.Height })];
            fixed (IntPtr* data = numbers)
            {
                XChangeProperty(
                    Display, window, Atom(BlurProperty), cardinals, bits, replace, data, numbers.Length);
            }
        }

        XFlush(Display);
    }

    public static unsafe void SetText(IntPtr window, string property, string text)
    {
        if (Display == 0) return;

        const int strings = 31, bits = 8, replace = 0;
        var bytes = System.Text.Encoding.UTF8.GetBytes(text);
        fixed (byte* data = bytes)
        {
            XChangeProperty(Display, window, Atom(property), strings, bits, replace, (IntPtr*)data, bytes.Length);
        }

        XFlush(Display);
    }

    public static IntPtr Atom(string name) => Atom(Display, name);
    private static IntPtr Atom(IntPtr display, string name) => XInternAtom(display, name, false);

    // Returns an empty array if the property does not exist or the window was closed.
    private static unsafe IntPtr[] ReadProperty(IntPtr display, IntPtr window, string name)
    {
        var result = XGetWindowProperty(
            display, window, Atom(display, name), 0, Max, false, AnyType, out _, out var bits, out var count, out _,
            out var data);
        if (result != Success || data == null) return [];

        // 32-bit properties are returned as "long", which has 64 bits on most systems.
        var all = bits == 32 ? new ReadOnlySpan<IntPtr>(data, (int)count).ToArray() : [];
        XFree(data);
        return all;
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct MonitorInfo
    {
        public IntPtr Name;
        public int IsPrimary, IsAutomatic, OutputCount, X, Y, Width, Height, Millimeters, MillimetersHigh;
        public void* Outputs;
    }

    // XSetWindowAttributes.
    [StructLayout(LayoutKind.Sequential)]
    private struct WindowAttributes
    {
        public nuint BackgroundPixmap, BackgroundPixel, BorderPixmap, BorderPixel;
        public int BitGravity, WindowGravity, BackingStore;
        public nuint BackingPlanes, BackingPixel;
        public int SaveUnder;
        public nint EventMask, DoNotPropagate;
        public int OverrideRedirect;
        public nuint Colormap, Cursor;
    }

    // XSizeHints.
    [StructLayout(LayoutKind.Sequential)]
    private struct SizeHints
    {
        public nint Flags;
        public int X, Y, Width, Height, MinWidth, MinHeight, MaxWidth, MaxHeight, StepWidth, StepHeight;
        public int MinAspectX, MinAspectY, MaxAspectX, MaxAspectY, BaseWidth, BaseHeight, Gravity;
    }

    // XWindowAttributes.
    [StructLayout(LayoutKind.Sequential)]
    private struct WindowState
    {
        public int X, Y, Width, Height, BorderWidth, Depth;
        public IntPtr Visual, Root;
        public int Class, BitGravity, WindowGravity, BackingStore;
        public nuint BackingPlanes, BackingPixel;
        public int SaveUnder;
        public IntPtr Colormap;
        public int IsColormapInstalled, MapState;
        public nint AllEvents, OwnEvents, DoNotPropagate;
        public int OverrideRedirect;
        public IntPtr Screen;
    }

    // XClientMessageEvent, padded to the size of the XEvent union.
    [StructLayout(LayoutKind.Sequential, Size = 24 * 8)]
    private unsafe struct ClientMessage
    {
        public int Type;
        public nuint Serial;
        public int IsSent;
        public IntPtr Display, Window, MessageType;
        public int Format;
        public Numbers Data;
    }

    [System.Runtime.CompilerServices.InlineArray(5)]
    private struct Numbers
    {
        private nint _first;
    }

    [LibraryImport("libXrandr.so.2")]
    private static unsafe partial MonitorInfo* XRRGetMonitors(
        IntPtr display, IntPtr window, [MarshalAs(UnmanagedType.Bool)] bool onlyActive, out int count);

    [LibraryImport("libXrandr.so.2")]
    private static unsafe partial void XRRFreeMonitors(MonitorInfo* monitors);

    [LibraryImport(Library)]
    private static partial int XGetGeometry(
        IntPtr display, IntPtr window, out IntPtr root, out int x, out int y, out uint width, out uint height,
        out uint border, out uint depth);

    [LibraryImport(Library)]
    private static partial int XTranslateCoordinates(
        IntPtr display, IntPtr window, IntPtr to, int x, int y, out int newX, out int newY, out IntPtr child);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr XOpenDisplay(string? name);

    [LibraryImport(Library)]
    private static partial IntPtr XDefaultRootWindow(IntPtr display);

    [LibraryImport(Library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool XQueryPointer(
        IntPtr display, IntPtr window, out IntPtr root, out IntPtr child, out int rootX, out int rootY, out int x,
        out int y, out uint buttons);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr XInternAtom(
        IntPtr display, string name, [MarshalAs(UnmanagedType.Bool)] bool onlyIfExists);

    [LibraryImport(Library)]
    private static unsafe partial int XGetWindowProperty(
        IntPtr display, IntPtr window, IntPtr property, nint offset, nint length,
        [MarshalAs(UnmanagedType.Bool)] bool delete, IntPtr type, out IntPtr actualType, out int bits,
        out nuint count, out nuint left, out void* data);

    [LibraryImport(Library)]
    private static unsafe partial int XChangeProperty(
        IntPtr display, IntPtr window, IntPtr property, IntPtr type, int bits, int mode, IntPtr* data, int count);

    [LibraryImport(Library)]
    private static partial int XDeleteProperty(IntPtr display, IntPtr window, IntPtr property);

    [LibraryImport(Library)]
    private static unsafe partial int XChangeWindowAttributes(
        IntPtr display, IntPtr window, nuint which, WindowAttributes* values);

    [LibraryImport(Library)]
    private static partial int XDefaultScreen(IntPtr display);

    [LibraryImport(Library)]
    private static partial int XResizeWindow(IntPtr display, IntPtr window, uint width, uint height);

    [LibraryImport(Library)]
    private static partial int XMoveWindow(IntPtr display, IntPtr window, int x, int y);

    [LibraryImport(Library)]
    private static partial int XMoveResizeWindow(
        IntPtr display, IntPtr window, int x, int y, uint width, uint height);

    [LibraryImport(Library)]
    private static partial int XGetWMNormalHints(
        IntPtr display, IntPtr window, out SizeHints hints, out nint supplied);

    [LibraryImport(Library)]
    private static partial void XSetWMNormalHints(IntPtr display, IntPtr window, in SizeHints hints);

    [LibraryImport(Library)]
    private static partial int XGetWindowAttributes(IntPtr display, IntPtr window, out WindowState state);

    [LibraryImport(Library)]
    private static partial int XWithdrawWindow(IntPtr display, IntPtr window, int screen);

    [LibraryImport(Library)]
    private static partial int XMapRaised(IntPtr display, IntPtr window);

    [LibraryImport(Library)]
    private static unsafe partial int XSendEvent(
        IntPtr display, IntPtr window, [MarshalAs(UnmanagedType.Bool)] bool propagate, nint mask, void* message);

    [LibraryImport(Library)]
    private static partial IntPtr XGetSelectionOwner(IntPtr display, IntPtr selection);

    [LibraryImport(Library)]
    private static partial int XRaiseWindow(IntPtr display, IntPtr window);

    [LibraryImport(Library)]
    private static partial int XFlush(IntPtr display);

    [LibraryImport(Library)]
    private static unsafe partial int XFree(void* data);
}
