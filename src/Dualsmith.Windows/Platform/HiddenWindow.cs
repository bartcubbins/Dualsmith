// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Dualsmith.Core;

namespace Dualsmith.Platform;

/// <summary>
/// Hidden window of the background process, required to receive messages about tray clicks, theme changes and the end
/// of the session. Work is processed sequentially on its thread.
/// </summary>
internal sealed class HiddenWindow : IDisposable
{
    // WS_POPUP, WS_EX_TOOLWINDOW
    private const uint Popup = 0x80000000, ToolWindow = 0x80;
    // WM_TIMER, WM_APP + 2
    private const uint Timer = 0x113, HasWork = 0x8000 + 2;
    private const nint StepTimer = 1, Hook = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public IntPtr Window;
        public uint Kind;
        public nint W, L;
        public uint Time;
        public int X, Y;
        public uint Private;
    }

    private delegate IntPtr SubclassProc(IntPtr window, uint message, nint w, nint l, nint id, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateWindowExW(
        uint moreStyles, string type, string? title, uint styles, int x, int y, int width, int height,
        IntPtr owner, IntPtr menu, IntPtr module, IntPtr parameter);

    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr window);
    [DllImport("user32.dll")]
    private static extern int GetMessageW(out Message message, IntPtr window, uint from, uint to);

    [DllImport("user32.dll")] private static extern IntPtr DispatchMessageW(ref Message message);
    [DllImport("user32.dll")] private static extern bool PostMessageW(IntPtr window, uint message, nint w, nint l);
    [DllImport("user32.dll")] private static extern void PostQuitMessage(int code);

    [DllImport("user32.dll")]
    private static extern nint SetTimer(IntPtr window, nint id, uint milliseconds, IntPtr proc);

    [DllImport("comctl32.dll")] private static extern bool SetWindowSubclass(
        IntPtr window, SubclassProc proc, nint id, IntPtr data);

    [DllImport("comctl32.dll")] private static extern IntPtr DefSubclassProc(
        IntPtr window, uint message, nint w, nint l);

    private readonly ConcurrentQueue<Action> _work = [];
    // Keeps the delegate alive.
    private readonly SubclassProc _proc;
    private Action? _step;

    public IntPtr Handle { get; }

    /// <summary>Raised for every message, with wParam and lParam.</summary>
    public event Action<uint, nint, nint>? MessageReceived;

    public HiddenWindow()
    {
        _proc = WindowProc;
        Handle = CreateWindowExW(
            ToolWindow, "Static", null, Popup, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        SetWindowSubclass(Handle, _proc, Hook, IntPtr.Zero);
    }

    /// <summary>Returns after <see cref="End"/>.</summary>
    /// <param name="step">Called immediately and then periodically.</param>
    public void Run(int milliseconds, Action step)
    {
        _step = step;
        SetTimer(Handle, StepTimer, (uint)milliseconds, IntPtr.Zero);
        Try(step);
        while (GetMessageW(out var message, IntPtr.Zero, 0, 0) > 0)
        {
            DispatchMessageW(ref message);
        }
    }

    /// <summary>Can be called from any thread.</summary>
    public void Post(Action work)
    {
        _work.Enqueue(work);
        PostMessageW(Handle, HasWork, 0, 0);
    }

    /// <summary>Must be called on the window's thread.</summary>
    public void End() => PostQuitMessage(0);

    private IntPtr WindowProc(IntPtr window, uint message, nint w, nint l, nint id, IntPtr data)
    {
        if (message == Timer && w == StepTimer)
        {
            Try(_step);
        }
        else if (message == HasWork)
        {
            while (_work.TryDequeue(out var work))
            {
                Try(work);
            }
        }
        else
        {
            Try(() => MessageReceived?.Invoke(message, w, l));
        }

        return DefSubclassProc(window, message, w, l);
    }

    // Exceptions must not reach the native window procedure.
    private static void Try(Action? work)
    {
        try
        {
            work?.Invoke();
        }
        catch (Exception ex)
        {
            ErrorLog.Once("In the background", ex);
        }
    }

    public void Dispose() => DestroyWindow(Handle);
}
