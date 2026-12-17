// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Effects;

namespace Dualsmith.ScreenLight;

/// <summary>
/// Reads the screen the user selected in the portal dialog. If the user declines or stops sharing, the dialog only
/// appears again after the screen effect is selected anew.
/// </summary>
internal sealed class WaylandScreenReader : IScreenReader
{
    private readonly CancellationTokenSource _end = new();
    private readonly Lock _lock = new();
    private ScreenPermission? _permission;
    private PipeWireVideo? _video;
    private TinyPicture? _newest;

    public bool IsCurrent => true;

    public WaylandScreenReader() => _ = StartCapture();

    // Not awaited, because the permission dialog may stay open for a long time.
    private async Task StartCapture()
    {
        try
        {
            var permission = await ScreenPermission.RequestAccess(_end.Token);
            if (permission == null) return;

            lock (_lock)
            {
                _permission = permission;
                if (_end.IsCancellationRequested)
                {
                    permission.Dispose();
                    return;
                }

                _video = new PipeWireVideo(
                    permission.Remote, permission.Stream, tiny => Volatile.Write(ref _newest, tiny));
            }
        }
        catch (OperationCanceledException)
        {
            // Another effect was selected in the meantime.
        }
        catch (Exception ex)
        {
            ErrorLog.Once("Screen for the light", ex);
        }
    }

    public void Read(SeeScreen see)
    {
        if (Interlocked.Exchange(ref _newest, null) is { } tiny)
        {
            see(tiny.Bgra, tiny.Width, tiny.Height, tiny.Stride);
        }
    }

    public void Dispose()
    {
        _end.Cancel();
        lock (_lock)
        {
            _video?.Dispose();
            _permission?.Dispose();
        }
    }
}
