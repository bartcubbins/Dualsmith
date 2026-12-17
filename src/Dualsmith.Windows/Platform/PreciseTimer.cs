// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Dualsmith.Core;

namespace Dualsmith.Platform;

/// <summary>High-resolution timer. Thread.Sleep can be 15 ms late, which is longer than an audio block.</summary>
internal sealed class PreciseTimer : IPreciseTimer
{
    // CREATE_WAITABLE_TIMER_HIGH_RESOLUTION and TIMER_ALL_ACCESS.
    private const uint HighResolution = 2, AllAccess = 0x1F0003;
    private readonly nint _handle = CreateWaitableTimerExW(0, 0, HighResolution, AllAccess);

    public void Wait(double seconds)
    {
        // In units of 100 ns, negative = relative.
        var due = -(long)(seconds * 1e7);
        if (_handle != 0 && SetWaitableTimer(_handle, in due, 0, 0, 0, false))
        {
            WaitForSingleObject(_handle, 1000);
        }
        else
        {
            Thread.Sleep((int)(seconds * 1000));
        }
    }

    public void Dispose()
    {
        if (_handle != 0)
        {
            CloseHandle(_handle);
        }
    }

    [DllImport("kernel32.dll")] private static extern nint CreateWaitableTimerExW(
        nint security, nint name, uint flags, uint access);

    [DllImport("kernel32.dll")] private static extern bool SetWaitableTimer(
        nint timer, in long due, int period, nint done, nint argument, bool resume);

    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(nint handle, uint milliseconds);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
}
