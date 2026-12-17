// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Security.Cryptography;
using System.Text;

namespace Dualsmith.Platform;

/// <summary>
/// Two instances would conflict over the controller and the settings, so another one only activates the first and
/// exits. A custom data folder has its own instance. The thread that calls <see cref="TryAcquire"/> must live as
/// long as the app.
/// </summary>
public sealed class SingleInstance(string? customFolder) : IDisposable
{
    private readonly string _suffix = customFolder == null
        ? ""
        : "."
            + Convert.ToHexString(
                SHA256.HashData(
                    Encoding.UTF8.GetBytes(
                        Path.TrimEndingDirectorySeparator(Path.GetFullPath(customFolder)).ToUpperInvariant())))[..16];

    // The installer uses the same names for the mutex and QuitRequest.
    private Mutex? _mutex;

    /// <summary>Signalled by another instance to show the window.</summary>
    public EventWaitHandle? ShowRequest { get; private set; }

    /// <summary>Signalled by the installer, so that files can be replaced.</summary>
    public EventWaitHandle? QuitRequest { get; private set; }

    /// <param name="show">Ask the running instance to show its window.</param>
    /// <param name="patience">How long to wait for an instance that is exiting.</param>
    /// <returns>False if another instance is running.</returns>
    public bool TryAcquire(bool show, TimeSpan patience)
    {
        try
        {
            _mutex = new Mutex(false, "Dualsmith.SingleInstance" + _suffix);
            ShowRequest = new EventWaitHandle(false, EventResetMode.AutoReset, "Dualsmith.Show" + _suffix);
            QuitRequest = new EventWaitHandle(false, EventResetMode.AutoReset, "Dualsmith.Quit" + _suffix);
            if (Wait(TimeSpan.Zero)) return true;

            if (show)
            {
                ShowRequest.Set();
            }

            if (!Wait(patience)) return false;

            // Signals left over from the previous instance.
            ShowRequest.Reset();
            QuitRequest.Reset();
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            // The other instance runs as administrator.
            return false;
        }
    }

    private bool Wait(TimeSpan time)
    {
        try
        {
            return _mutex!.WaitOne(time);
        }
        catch (AbandonedMutexException)
        {
            // Abandoned, because the other instance has exited.
            return true;
        }
    }

    public void Dispose()
    {
        _mutex?.Dispose();
        ShowRequest?.Dispose();
        QuitRequest?.Dispose();
    }
}
