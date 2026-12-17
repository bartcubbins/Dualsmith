// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;

namespace Dualsmith.Core.Effects;

/// <param name="bgra">Pixels of a small picture, 4 bytes each.</param>
/// <param name="stride">Row pitch in bytes.</param>
public delegate void SeeScreen(ReadOnlySpan<byte> bgra, int width, int height, int stride);

/// <summary>Captures the screen as a tiny picture.</summary>
public interface IScreenReader : IDisposable
{
    /// <summary>False if the capture is no longer valid and has to be recreated.</summary>
    bool IsCurrent { get; }

    /// <summary>Invokes the callback only for new frames.</summary>
    void Read(SeeScreen see);
}

/// <summary>
/// Captures the screen of the foreground window for the lighting. Shared by all controllers and only active while
/// needed. Pictures are never stored or sent.
/// </summary>
/// <param name="open">Opens the screen reader on its own thread.</param>
/// <param name="isUsual">
/// Expected errors, for example while the resolution changes, a password prompt is shown or the graphics driver
/// restarts. These are retried without logging.
/// </param>
public sealed class ScreenMeter(Func<IScreenReader> open, Func<Exception, bool> isUsual)
{
    private const int TickMs = 66, StopAfterMs = 2000, TryAgainMs = 1000;

    private readonly Lock _lock = new();
    private Thread? _thread;
    private long _asked, _moved;
    private ScreenColors _colors = new();

    public (byte R, byte G, byte B) GetColor()
    {
        lock (_lock)
        {
            _asked = Environment.TickCount64;
            if (_thread == null)
            {
                _colors = new ScreenColors();
                _moved = Stopwatch.GetTimestamp();
                _thread = new Thread(Run)
                {
                    IsBackground = true,
                    Name = "Screen for the light",
                    Priority = ThreadPriority.BelowNormal
                };
                _thread.Start();
            }

            _colors.Move(Stopwatch.GetElapsedTime(_moved).TotalSeconds);
            _moved = Stopwatch.GetTimestamp();
            return _colors.Now;
        }
    }

    private void Run()
    {
        IScreenReader? reader = null;
        var pause = 0L;

        try
        {
            while (true)
            {
                Thread.Sleep(TickMs);
                lock (_lock)
                {
                    if (Environment.TickCount64 - _asked >= StopAfterMs)
                    {
                        _thread = null;
                        return;
                    }
                }

                if (Environment.TickCount64 < pause) continue;

                try
                {
                    if (reader is { IsCurrent: false })
                    {
                        reader.Dispose();
                        reader = null;
                    }

                    reader ??= open();
                    reader.Read(Analyze);
                }
                catch (Exception ex)
                {
                    if (!isUsual(ex))
                    {
                        ErrorLog.Once("Screen for the light", ex);
                    }

                    reader?.Dispose();
                    reader = null;
                    pause = Environment.TickCount64 + TryAgainMs;
                }
            }
        }
        finally
        {
            reader?.Dispose();
        }
    }

    private void Analyze(ReadOnlySpan<byte> bgra, int width, int height, int stride)
    {
        lock (_lock)
        {
            _colors.Analyze(bgra, width, height, stride);
        }
    }
}
