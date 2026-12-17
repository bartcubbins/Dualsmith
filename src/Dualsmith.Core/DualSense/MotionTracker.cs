// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;

namespace Dualsmith.Core.DualSense;

/// <summary>
/// Orientation from gyroscope and accelerometer. Sensor axes: x right, y out of the face, z towards the player,
/// rotation follows the right-hand rule. There is no compass, so the heading can drift slowly.
/// </summary>
public sealed class MotionTracker
{
    // The controller is at rest below this angular speed (degrees per second) and within this deviation from 1 g.
    private const float StillSpeed = 2, StillGravity = 0.05f;

    // While the controller is shaken, the accelerometer does not show which way is up.
    private const float SteadyGravity = 0.2f;

    // The learning rate of the gyroscope bias per sample. At 250 or more samples per second it settles within a few
    // seconds at rest.
    private const float BiasStep = 0.002f;

    // The first samples only initialise the tilt.
    private const int FirstSamples = 50;

    private readonly object _lock = new();
    private Quaternion _q = Quaternion.Identity, _reference = Quaternion.Identity;
    private Vector3 _bias;
    private uint _lastTime;
    private int _samples;

    /// <summary>Rotation since the last <see cref="Recenter"/>, in sensor axes.</summary>
    public Quaternion Relative
    {
        get { lock (_lock) return Quaternion.Normalize(Quaternion.Inverse(_reference) * _q); }
    }

    public void Recenter()
    {
        lock (_lock)
        {
            _reference = _q;
        }
    }

    public void Feed(InputState s, ImuCalibration? imu)
    {
        if (!s.IsFullReport) return;

        var (gx, gy, gz) = imu?.GyroDps(s.GyroX, s.GyroY, s.GyroZ)
            ?? ImuCalibration.DefaultGyro(s.GyroX, s.GyroY, s.GyroZ);
        var (ax, ay, az) = imu?.AccelG(s.AccelX, s.AccelY, s.AccelZ)
            ?? ImuCalibration.DefaultAccel(s.AccelX, s.AccelY, s.AccelZ);
        // Sensor clock in units of 1/3 us, wraps around every 24 minutes.
        var dt = unchecked(s.SensorTimestamp - _lastTime) / 3_000_000f;
        _lastTime = s.SensorTimestamp;
        Feed(new Vector3((float)gx, (float)gy, (float)gz), new Vector3((float)ax, (float)ay, (float)az), dt);
    }

    /// <param name="gyro">Degrees per second.</param>
    /// <param name="accel">In g, pointing up at rest.</param>
    public void Feed(Vector3 gyro, Vector3 accel, float dt)
    {
        lock (_lock)
        {
            var g = accel.Length();
            var still = gyro.Length() < StillSpeed && MathF.Abs(g - 1) < StillGravity;

            // The angular rate at rest is the bias.
            if (still)
            {
                _bias = Vector3.Lerp(_bias, gyro, BiasStep);
            }

            if (g > 0.5f && _samples < FirstSamples)
            {
                // First sample: take the tilt from gravity.
                _samples++;
                _q = _reference = FromTo(accel / g, Vector3.UnitY);
                return;
            }

            // The rotation during a gap is unknown.
            if (dt is <= 0 or > 0.1f) return;

            // Complementary filter: the gyroscope is precise but drifts, so slowly correct the result towards the
            // gravity vector of the accelerometer.
            var w = (gyro - _bias) * (MathF.PI / 180);
            if (MathF.Abs(g - 1) < SteadyGravity)
            {
                var up = Vector3.Transform(Vector3.UnitY, Quaternion.Inverse(_q));
                w += Vector3.Cross(accel / g, up);
            }

            var angle = w.Length() * dt;
            if (angle > 1e-7f)
            {
                _q = Quaternion.Normalize(_q * Quaternion.CreateFromAxisAngle(Vector3.Normalize(w), angle));
            }
        }
    }

    private static Quaternion FromTo(Vector3 a, Vector3 b)
    {
        var d = Vector3.Dot(a, b);
        // Opposite vectors: any axis works, and the formula below would divide by zero.
        if (d < -0.999f) return Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI);
        return Quaternion.Normalize(new Quaternion(Vector3.Cross(a, b), 1 + d));
    }
}
