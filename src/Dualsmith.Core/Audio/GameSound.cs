// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;

namespace Dualsmith.Core.Audio;

/// <summary>
/// Captures the audio of the foreground program, so that chat, music and system sounds do not trigger haptics.
/// </summary>
internal sealed class GameSound : IDisposable
{
    private const double CheckSeconds = 0.5;

    private readonly Stopwatch _sinceCheck = new();
    private IPcSound? _sound;
    private int _process;

    /// <param name="behind">See <see cref="IPcSound.Behind"/>.</param>
    public bool Read(Span<short> block, int behind)
    {
        if (!_sinceCheck.IsRunning || _sinceCheck.Elapsed.TotalSeconds > CheckSeconds)
        {
            _sinceCheck.Restart();
            UpdateSource();
        }

        if (_sound == null) return false;

        _sound.Behind = behind;
        return _sound.Read(block);
    }

    private void UpdateSource()
    {
        if (AppPlatform.Current.Programs.InFront is not { } process || process == _process) return;

        _sound?.Dispose();
        _sound = process == 0 ? null : AppPlatform.Current.Sound.ListenTo(process);
        _process = process;
    }

    public void Dispose() => _sound?.Dispose();
}
