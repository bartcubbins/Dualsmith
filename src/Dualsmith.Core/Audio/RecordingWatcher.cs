// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.Audio;

/// <summary>
/// Keeps the haptics of games out of recordings and streams while the setting is on. Checks regularly, because the game
/// and the recording program can be started at any time.
/// </summary>
/// <param name="recorders">Null if the system does not support it.</param>
internal sealed class RecordingWatcher(IRecorders? recorders, Func<bool> isOn) : IDisposable
{
    private const int EveryMs = 2000;

    private readonly Lock _lock = new();
    private Timer? _timer;
    private bool _wasOn, _isOver;

    public void Start()
    {
        if (recorders != null)
        {
            _timer = new Timer(_ => Step(), null, 0, EveryMs);
        }
    }

    public void Step() => Mute(isOn());

    private void Mute(bool on)
    {
        // If a step is delayed by a slow driver, do not queue further ones.
        if (!_lock.TryEnter()) return;

        try
        {
            if (_isOver || !on && !_wasOn) return;

            recorders?.Mute(on);
            _wasOn = on;
        }
        catch (Exception ex)
        {
            ErrorLog.Once("Haptics in recordings", ex);
        }
        finally
        {
            _lock.Exit();
        }
    }

    /// <summary>Restores the sound of the recording programs.</summary>
    public void Dispose()
    {
        _timer?.Dispose();
        lock (_lock)
        {
            Mute(false);
            _isOver = true;
        }
    }
}
