// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Emulation;

public enum GyroMeasuring { None, Running, Done, TooBig }

/// <summary>Measures the gyroscope bias while the controller lies still, either continuously or on request.</summary>
/// <param name="save">The user has started the measurement that has just finished.</param>
public sealed class GyroCalibrator(GyroCalibration settings, Action save)
{
    private const double WindowSeconds = 0.5, StillDps = 1.5, StillG = 0.03;
    private const double NeededSeconds = 3;

    // Automatic calibration only accepts small offsets, because a slow steady rotation looks the same.
    private const double MaxAutomatic = 8, MaxManual = 25;

    private readonly Lock _lock = new();
    private ReportClock _clock;
    // Current window.
    private Vector3 _low, _high, _sum, _lowG, _highG;
    private int _count;
    private double _window;
    // Sum of all consecutive windows without movement.
    private Vector3 _stillSum;
    private int _stillCount;
    private double _still;
    private Vector3 _speed;
    private Vector3? _rest;

    /// <summary>
    /// Set if another process does the calibration: true starts and false cancels it. See <see cref="SetState"/>.
    /// </summary>
    internal Action<bool>? Elsewhere { get; init; }

    /// <summary>Applies the progress reported by the other process.</summary>
    internal void SetState(GyroMeasuring state, double progress, float[]? rest)
    {
        lock (_lock)
        {
            (State, Progress) = (state, progress);
            _rest = rest is [var x, var y, var z] ? new Vector3(x, y, z) : null;
        }
    }

    public GyroMeasuring State { get; private set; }

    /// <summary>Progress of a manual calibration, 0..1. Resets when the controller is moved.</summary>
    public double Progress { get; private set; }

    /// <summary>Uncorrected rotation speed in degrees per second, smoothed for display.</summary>
    public Vector3 Speed
    {
        get { lock (_lock) return _speed; }
    }

    /// <summary>Uncorrected reading while the controller was still, null if not known yet.</summary>
    public Vector3? Rest
    {
        get { lock (_lock) return _rest; }
    }

    /// <summary>Starts as soon as the controller lies still.</summary>
    public void Start()
    {
        if (Elsewhere != null)
        {
            Elsewhere(true);
            return;
        }

        lock (_lock)
        {
            _count = _stillCount = 0;
            _still = Progress = 0;
            _stillSum = Vector3.Zero;
            State = GyroMeasuring.Running;
        }
    }

    public void Cancel()
    {
        if (Elsewhere != null)
        {
            Elsewhere(false);
            return;
        }

        lock (_lock)
        {
            (State, Progress) = (GyroMeasuring.None, 0);
        }
    }

    /// <summary>Must be called for every report, on the input thread.</summary>
    public void Feed(InputState s, ImuCalibration? imu)
    {
        lock (_lock)
        {
            var dt = _clock.Next(s);
            var running = State == GyroMeasuring.Running;
            if (!s.IsFullReport) return;

            var (gyro, accel) = Read(s, imu);
            _speed = Vector3.Lerp(_speed, gyro, (float)(1 - Math.Exp(-dt / 0.15)));

            var isStill = Add(gyro, accel, dt);
            if (!isStill)
            {
                _still = 0;
                _stillCount = 0;
                _stillSum = Vector3.Zero;
            }

            if (running)
            {
                Progress = Math.Min(1, (_still + (_count == 0 ? 0 : _window)) / NeededSeconds);
            }

            if (!isStill || _window < WindowSeconds) return;

            var mean = _sum / _count;
            _still += _window;
            _stillCount += _count;
            _stillSum += _sum;
            _count = 0;

            if (mean.Length() <= MaxManual)
            {
                _rest = _rest is { } before ? Vector3.Lerp(before, mean, 0.2f) : mean;
            }

            if (running)
            {
                if (_still < NeededSeconds) return;

                mean = _stillSum / _stillCount;
                State = mean.Length() > MaxManual ? GyroMeasuring.TooBig : GyroMeasuring.Done;
                if (State == GyroMeasuring.TooBig) return;

                settings.Set(mean, DateTime.Now);
                // Verify the result with new values.
                _rest = null;
                save();

                return;
            }

            if (!settings.Automatic || mean.Length() > MaxAutomatic) return;
            // Apply the first result immediately, then follow slowly.
            settings.Set(settings.At == null ? mean : Vector3.Lerp(settings.Bias, mean, 0.3f), DateTime.Now);
        }
    }

    public static (Vector3 Gyro, Vector3 Accel) Read(InputState s, ImuCalibration? imu)
    {
        var (gx, gy, gz) = imu?.GyroDps(s.GyroX, s.GyroY, s.GyroZ)
            ?? ImuCalibration.DefaultGyro(s.GyroX, s.GyroY, s.GyroZ);
        var (ax, ay, az) = imu?.AccelG(s.AccelX, s.AccelY, s.AccelZ)
            ?? ImuCalibration.DefaultAccel(s.AccelX, s.AccelY, s.AccelZ);
        return (new Vector3((float)gx, (float)gy, (float)gz), new Vector3((float)ax, (float)ay, (float)az));
    }

    // Returns false if the controller moved, which restarts the window.
    private bool Add(Vector3 gyro, Vector3 accel, double dt)
    {
        if (_count == 0)
        {
            _low = gyro;
            _high = gyro;
            _lowG = accel;
            _highG = accel;
            _sum = Vector3.Zero;
            _window = 0;
        }

        _low = Vector3.Min(_low, gyro);
        _high = Vector3.Max(_high, gyro);
        _lowG = Vector3.Min(_lowG, accel);
        _highG = Vector3.Max(_highG, accel);
        _sum += gyro;
        _count++;
        _window += dt;
        if (MaxComponent(_high - _low) <= StillDps && MaxComponent(_highG - _lowG) <= StillG) return true;

        _count = 0;
        return false;
    }

    private static float MaxComponent(Vector3 v) => Math.Max(v.X, Math.Max(v.Y, v.Z));
}
