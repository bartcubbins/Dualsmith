// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Emulation;

/// <summary>
/// Converts gyroscope data to aiming. Smooths slow movements without delaying fast ones. The bias comes from
/// <see cref="GyroCalibrator"/>.
/// </summary>
public sealed class GyroAim
{
    private const double SmoothSeconds = 0.06, SmoothBelowDps = 60;
    private const double AccelerateFrom = 10, AccelerateTo = 120;

    private Vector3 _up = Vector3.UnitY;
    private ReportClock _clock;
    // Degrees still held back by the smoothing.
    private double _restX, _restY;
    private bool _toggled, _wasCombo;

    /// <summary>
    /// Must be called for every report, even if the gyroscope is not used, to keep track of the orientation.
    /// </summary>
    /// <param name="bias">Angular rate at rest, degrees per second.</param>
    /// <returns>Degrees per second to the right and down, and the elapsed time in seconds.</returns>
    public (double X, double Y, double Seconds) Feed(
        InputState s, EmulationSettings e, Vector3 bias, ImuCalibration? imu)
    {
        var active = IsActive(s, e);
        var dt = _clock.Next(s);
        if (!s.IsFullReport) return (0, 0, dt);

        var (gyro, accel) = GyroCalibrator.Read(s, imu);
        if (accel.Length() > 0.3f)
        {
            _up = Vector3.Lerp(_up, Vector3.Normalize(accel), (float)(1 - Math.Exp(-dt / 0.1)));
        }

        if (!active)
        {
            _restX = _restY = 0;
            return (0, 0, dt);
        }

        gyro -= bias;
        // Right-hand rule: right and down are negative.
        var x = -Sideways(gyro, e.GyroAxis);
        var y = -(double)gyro.X;
        var speed = Math.Sqrt(x * x + y * y);

        // Without a step at the edge, otherwise slow aiming would get stuck.
        if (speed < e.GyroDeadzoneDps)
        {
            x = x * speed / e.GyroDeadzoneDps;
            y = y * speed / e.GyroDeadzoneDps;
        }

        var limit = SmoothBelowDps * Math.Clamp(e.GyroSmoothing, 0, 1);
        if (limit > 0)
        {
            // Slow movements pass through a buffer that drains over time. Nothing is lost, so the same rotation always
            // results in the same distance.
            var direct = Math.Clamp((speed - limit / 2) / (limit / 2), 0, 1);
            _restX += x * (1 - direct) * dt;
            _restY += y * (1 - direct) * dt;
            var part = 1 - Math.Exp(-dt / SmoothSeconds);
            var outX = _restX * part;
            var outY = _restY * part;

            _restX -= outX;
            _restY -= outY;
            x = x * direct + outX / dt;
            y = y * direct + outY / dt;
        }

        var more = 1 + Math.Max(0, e.GyroAcceleration) * Math.Clamp(
            (speed - AccelerateFrom) / (AccelerateTo - AccelerateFrom), 0, 1);
        return (x * more * e.GyroSensitivityX * (e.GyroInvertX
            ? -1
            : 1), y * more * e.GyroSensitivityY * (e.GyroInvertY ? -1 : 1), dt);
    }

    private double Sideways(Vector3 gyro, GyroAxis axis)
    {
        switch (axis)
        {
            case GyroAxis.Yaw: return gyro.Y;
            case GyroAxis.Roll: return gyro.Z;
            default:
                // Rotate around the vertical axis of the room, regardless of how the controller is held. With some
                // tolerance, because nobody rotates exactly around it.
                var up = _up.LengthSquared() > 0.01f ? Vector3.Normalize(_up) : Vector3.UnitY;
                var world = gyro.Y * up.Y + gyro.Z * up.Z;
                return Math.Sign(world) * Math.Min(
                    Math.Abs(world) * 1.41, Math.Sqrt(gyro.Y * gyro.Y + gyro.Z * gyro.Z));
        }
    }

    private bool IsActive(InputState s, EmulationSettings e)
    {
        var combo = s.IsPressed(Buttons.L3) && s.IsPressed(Buttons.R3);
        if (combo && !_wasCombo)
        {
            _toggled = !_toggled;
        }

        _wasCombo = combo;
        return e.GyroActivation switch
        {
            GyroActivation.Always => true,
            GyroActivation.WhileL2 => s.L2 > 40,
            GyroActivation.WhileR1 => s.IsPressed(Buttons.R1),
            GyroActivation.WhileL1 => s.IsPressed(Buttons.L1),
            GyroActivation.WhileTouching => s.Touch0.Active,
            GyroActivation.UnlessTouching => !s.Touch0.Active,
            GyroActivation.ToggleL3R3 => _toggled,
            _ => false,
        };
    }
}
