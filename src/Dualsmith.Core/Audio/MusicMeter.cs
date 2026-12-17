// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Effects;

namespace Dualsmith.Core.Audio;

/// <summary>
/// Analyses the default audio output for the music effects. Shared by all controllers and only active while an effect
/// needs it.
/// </summary>
public static class MusicMeter
{
    private const int TickMs = 10, StopAfterMs = 2000, SilenceAfterMs = 60;
    private static readonly object Lock = new();
    private static Thread? _thread;
    private static long _asked;
    private static MusicLevels _now;

    public static MusicLevels GetLevels()
    {
        lock (Lock)
        {
            _asked = Environment.TickCount64;
            if (_thread == null)
            {
                _thread = new Thread(Run) { IsBackground = true, Name = "Music for the light" };
                _thread.Start();
            }

            return _now;
        }
    }

    private static void Run()
    {
        // Only captured, so the output of a controller is fine too.
        using var sound = AppPlatform.Current.Sound.Listen(null, controllersToo: true);
        var music = new MusicAnalyzer();
        var block = new short[DualSense.SoundReports.BlockSamples * 2];
        var heard = Environment.TickCount64;

        while (true)
        {
            Thread.Sleep(TickMs);
            try
            {
                while (sound.Read(block))
                {
                    music.Feed(block);
                    heard = Environment.TickCount64;
                }
            }
            catch (Exception ex)
            {
                // The light fades out.
                ErrorLog.Once("Music for the light", ex);
            }

            // Windows delivers no data while nothing is playing.
            if (Environment.TickCount64 - heard > SilenceAfterMs)
            {
                block.AsSpan().Clear();
                music.Feed(block);
            }

            lock (Lock)
            {
                _now = music.Now;
                if (Environment.TickCount64 - _asked < StopAfterMs) continue;

                _now = default;
                _thread = null;
                return;
            }
        }
    }
}
