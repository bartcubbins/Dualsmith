// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.Audio;

/// <summary>
/// Haptics from game audio for controllers connected by cable, where the motors are part of the audio device. See
/// <see cref="BluetoothSound"/> for Bluetooth.
/// </summary>
public sealed class CableHaptics(DualSenseDevice device, Guid container) : IDisposable
{
    private const double StepSeconds = 0.005, SearchSeconds = 5;

    private readonly Lock _lock = new();
    private Thread? _thread;
    private HapticsFeel? _feel;
    private bool _isDisposed;

    /// <summary>Null disables haptics.</summary>
    public HapticsFeel? Feel
    {
        get => _feel;
        set
        {
            lock (_lock)
            {
                _feel = value;
                if (value == null || _thread != null || _isDisposed) return;

                _thread = new Thread(Run)
                {
                    IsBackground = true, Name = "Haptics with a cable", Priority = ThreadPriority.Highest
                };
                _thread.Start();
            }
        }
    }

    // The playback thread. Exits when haptics are no longer needed.
    private void Run()
    {
        IMotorOutput? motors = null;
        try
        {
            var platform = AppPlatform.Current.Sound;
            using var priority = platform.RaiseThreadPriority();
            using var timer = platform.CreateTimer();
            using var game = new GameSound();

            var haptics = new SoundHaptics();
            var smooth = new MotorSamples();
            var block = new short[SoundReports.BlockSamples * 2];
            var felt = new sbyte[SoundReports.VibrationBytes];
            var output = new short[SoundReports.BlockSamples * MotorSamples.Channels];
            var searched = 0L;

            while (NextFeel() is { } feel)
            {
                timer.Wait(StepSeconds);
                if (motors == null && (searched == 0 ||
                    Stopwatch.GetElapsedTime(searched).TotalSeconds > SearchSeconds))
                {
                    motors = platform.OpenMotors(container);
                    searched = Stopwatch.GetTimestamp();
                }

                while (game.Read(block, 0))
                {
                    haptics.Convert(block, feel, felt);
                    smooth.Convert(felt, output);

                    if (device.OutputEnabled && motors?.Write(output) == false)
                    {
                        motors.Dispose();
                        motors = null;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            // Not essential, the controller works without it.
            ErrorLog.Once("Haptics with a cable", ex);
            lock (_lock)
            {
                _thread = null;
                _feel = null;
            }
        }
        finally
        {
            motors?.Dispose();
        }
    }

    private HapticsFeel? NextFeel()
    {
        lock (_lock)
        {
            if (_feel != null && !_isDisposed) return _feel;

            _thread = null;
            return null;
        }
    }

    public void Dispose()
    {
        Thread? thread;
        lock (_lock)
        {
            _isDisposed = true;
            thread = _thread;
        }

        thread?.Join(500);
    }
}

/// <summary>
/// Upsamples motor data to the format of the audio device. Uses linear interpolation, because steps would be audible as
/// a buzz.
/// </summary>
internal sealed class MotorSamples
{
    public const int Channels = 4;
    private const int Times = SoundReports.SampleRate / SoundReports.VibrationRate;
    private const int Scale = short.MaxValue / sbyte.MaxValue;

    private int _left, _right;

    /// <param name="motors">Alternating samples for the left and right motor.</param>
    /// <param name="samples">Four channels, see <see cref="IMotorOutput.Write"/>. The audible ones are silent.</param>
    public void Convert(ReadOnlySpan<sbyte> motors, Span<short> samples)
    {
        samples.Clear();
        for (var i = 0; i < motors.Length; i += 2)
        {
            var (left, right) = (motors[i] * Scale, motors[i + 1] * Scale);
            for (var j = 1; j <= Times; j++)
            {
                var at = (i / 2 * Times + j - 1) * Channels + 2;
                samples[at] = (short)(_left + (left - _left) * j / Times);
                samples[at + 1] = (short)(_right + (right - _right) * j / Times);
            }

            (_left, _right) = (left, right);
        }
    }
}
