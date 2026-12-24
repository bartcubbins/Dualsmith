// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Audio;

namespace Dualsmith.Platform;

/// <summary>Captures the audio of a program and its child processes on any output.</summary>
internal sealed class ProgramSound(int process) : IPcSound
{
    private readonly SoundQueue _queue = new();
    private Task<Wasapi.IAudioClient?> _opening = Open(process);
    private SoundCapture? _capture;

    public int Behind { get => _queue.Behind; set => _queue.Behind = value; }

    public bool Read(Span<short> block)
    {
        // The reader must not block until it is ready.
        if (_capture == null && _opening is { IsCompleted: true, Result: { } client })
        {
            _capture = new SoundCapture(client);
        }

        if (_capture?.Drain(_queue) == false)
        {
            _capture.Dispose();
            _capture = null;
            _queue.Clear();
            _opening = Open(process);
        }

        return _queue.Take(block);
    }

    private static async Task<Wasapi.IAudioClient?> Open(int process)
    {
        try
        {
            return await Wasapi.OpenProgram(process);
        }
        catch (Exception ex)
        {
            ErrorLog.Once("Sound of a program", ex);
            return null;
        }
    }

    public void Dispose() => _capture?.Dispose();
}
