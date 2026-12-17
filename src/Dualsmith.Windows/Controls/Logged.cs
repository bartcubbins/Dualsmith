// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Microsoft.UI.Dispatching;

namespace Dualsmith.Controls;

/// <summary>
/// Logs exceptions that never reach <see cref="Microsoft.UI.Xaml.Application.UnhandledException"/>: those in timers,
/// dispatcher callbacks and continuations. Without this the app would exit without any message.
/// </summary>
public static class Logged
{
    /// <summary>TryEnqueue with error logging.</summary>
    public static bool Post(this DispatcherQueue queue, Action work) => queue.TryEnqueue(() => Run(work));

    public static void Run(Action work)
    {
        try
        {
            work();
        }
        catch (Exception ex)
        {
            App.Log(ex);
            throw;
        }
    }

    /// <summary>Installs error logging for continuations on the UI thread.</summary>
    public static void WatchUnhandled()
    {
        if (SynchronizationContext.Current is { } now and not Context)
        {
            SynchronizationContext.SetSynchronizationContext(new Context(now));
        }
    }

    private sealed class Context(SynchronizationContext inner) : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) => inner.Post(_ => Run(() => d(state)), null);
        public override void Send(SendOrPostCallback d, object? state) => inner.Send(_ => Run(() => d(state)), null);
        public override SynchronizationContext CreateCopy() => new Context(inner.CreateCopy());
    }
}
