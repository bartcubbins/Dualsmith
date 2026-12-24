// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core;
using Dualsmith.Core.Audio;

namespace Dualsmith.Platform;

/// <summary>Captures the audio of a program and its child processes on any output.</summary>
internal sealed class ProgramSound(int process) : IPcSound
{
    private const double SearchSeconds = 1;

    private readonly RunningPrograms _programs = new();
    private readonly Stopwatch _sinceSearch = new();
    private readonly Lock _lock = new();
    private readonly List<Part> _parts = [];
    private readonly short[] _block = new short[SoundQueue.Block];
    private Task _search = Task.CompletedTask;
    private bool _isDisposed;

    public int Behind { get; set; }

    // One of the program's playback streams.
    private sealed class Part(uint number) : IDisposable
    {
        // Filled by the thread of the sound server.
        private readonly SoundQueue _queue = new();
        private SoundStream? _stream;

        public uint Number => number;
        public bool IsBroken => _stream is not { IsBroken: false };

        public void Open(SoundServer server) => _stream = server.RecordPlaying(number, samples =>
        {
            lock (_queue)
            {
                PcSound.Add(samples, _queue);
            }
        });

        public bool Read(Span<short> block, int behind)
        {
            lock (_queue)
            {
                _queue.Behind = behind;
                return _queue.Take(block);
            }
        }

        public void Dispose() => _stream?.Dispose();
    }

    public bool Read(Span<short> block)
    {
        // The reader must not block until the server responds.
        if (_search.IsCompleted && (!_sinceSearch.IsRunning || _sinceSearch.Elapsed.TotalSeconds > SearchSeconds))
        {
            _sinceSearch.Restart();
            _search = Task.Run(FindStream);
        }

        block.Clear();
        var isPlaying = false;
        lock (_lock)
        {
            foreach (var part in _parts)
            {
                if (!part.Read(_block, Behind)) continue;

                BlockPlayer.Mix(_block, block);
                isPlaying = true;
            }
        }

        return isPlaying;
    }

    private void FindStream()
    {
        try
        {
            var server = SoundServer.Current;
            var playing = (server?.Playing() ?? [])
                .Where(p => _programs.IsPartOf(p.Process, process)).Select(p => p.Number).ToList();

            lock (_lock)
            {
                if (_isDisposed) return;

                foreach (var part in _parts.Where(p => !playing.Contains(p.Number) || p.IsBroken).ToList())
                {
                    part.Dispose();
                    _parts.Remove(part);
                }

                foreach (var number in playing.Where(n => _parts.All(p => p.Number != n)))
                {
                    var part = new Part(number);
                    part.Open(server!);
                    _parts.Add(part);
                }
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Once("Sound of a program", ex);
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _isDisposed = true;
            _parts.ForEach(p => p.Dispose());
            _parts.Clear();
        }
    }
}
