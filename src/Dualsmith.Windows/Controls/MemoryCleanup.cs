// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime;
using Microsoft.UI.Dispatching;

namespace Dualsmith.Controls;

/// <summary>
/// Frees memory after a large page was closed. Most of it is native memory of WinUI that the garbage collector does not
/// know about, so it would run very late. <para> Full collections must run on the UI thread: they call into WinUI,
/// which crashes if the UI thread is creating an element at the same time. </para>
/// </summary>
internal static class MemoryCleanup
{
    private static DispatcherQueueTimer? _soon;

    /// <summary>
    /// Blocks full garbage collections until <see cref="CollectSoon"/> has run one on the UI thread, as other threads
    /// allocate a lot during startup.
    /// </summary>
    public static void DelayCollection() => GCSettings.LatencyMode = GCLatencyMode.LowLatency;

    /// <summary>Schedules a collection once the closed page is unreachable. Multiple calls are combined.</summary>
    public static void CollectSoon(DispatcherQueue queue)
    {
        if (_soon == null)
        {
            _soon = queue.CreateTimer();
            _soon.Interval = TimeSpan.FromSeconds(1.5);
            _soon.IsRepeating = false;
            _soon.Tick += (_, _) => Logged.Run(CollectNow);
        }

        if (!_soon.IsRunning)
        {
            _soon.Start();
        }
    }

    /// <summary>Collects immediately. UI thread only.</summary>
    public static async void CollectNow()
    {
        GCSettings.LatencyMode = GCLatencyMode.Interactive;
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
        // Some of them require the UI thread.
        await Task.Run(GC.WaitForPendingFinalizers);
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
    }
}
