// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Emulation;

/// <summary>State of the virtual controller after mapping.</summary>
public sealed class VirtualState
{
    // -1..1, Y positive = down.
    public double LX, LY, RX, RY;
    // 0..1
    public double LT, RT;
    public VirtualButtons Buttons;
    // DualShock 4: forward touches.
    public bool Touches = true;
}

/// <summary>
/// Maps DualSense input to <see cref="VirtualState"/> using the profile. Keeps state for the gyroscope and touchpad.
/// Keyboard and mouse are handled by <see cref="DesktopInput"/>. Runs on the input thread.
/// </summary>
public sealed class InputMapper
{
    private readonly GyroAim _gyro = new();
    private bool _touchWasActive;
    private int _touchStartX, _touchStartY;
    private readonly TrackpadMouse _trackpad = new(AppPlatform.Current.Mouse);
    private bool _trackpadOn;

    public VirtualState Map(InputState s, DeviceProfile p, ImuCalibration? imu)
    {
        var e = p.Emulation;
        var (left, right) = Sticks(s, p);
        var (lt, rt) = Triggers(s, p);

        if (e.Gyro is GyroMode.RightStick or GyroMode.LeftStick)
        {
            var (gx, gy, _) = _gyro.Feed(s, e, p.Gyro.Bias, imu);
            if (e.Gyro == GyroMode.RightStick)
            {
                right = AddGyro(right, gx, gy, e.GyroStickMinimum);
            }
            else
            {
                left = AddGyro(left, gx, gy, e.GyroStickMinimum);
            }
        }

        right = AddFinger(right, s, e);
        var isTrackpad = MovePointer(s, p);

        var v = new VirtualState { Touches = e.TouchpadToGame };
        foreach (var m in e.Mappings)
        {
            if (m.Target is VirtualButton.None or VirtualButton.Keyboard) continue;
            if (isTrackpad && !e.GameHasTouchpad && IsPadPress(m.Source)) continue;
            if (!IsSourcePressed(m.Source, s) || IsReleasedByTurbo(m, e)) continue;

            v.Buttons.Add(m.Target);
        }

        (v.LX, v.LY) = left;
        (v.RX, v.RY) = right;
        v.LT = v.Buttons.Contains(VirtualButton.LeftTriggerFull) ? 1 : lt;
        v.RT = v.Buttons.Contains(VirtualButton.RightTriggerFull) ? 1 : rt;

        return v;
    }

    // A stick that controls the PC is reported as centred.
    private static ((double x, double y) Left, (double x, double y) Right) Sticks(InputState s, DeviceProfile p)
    {
        var e = p.Emulation;

        (double x, double y) Read(byte x, byte y, StickTarget target, StickSettings settings)
        {
            if (target != StickTarget.Game) return default;
            return e.ApplyStickProcessing ? StickProcessor.Process(x, y, settings) : StickProcessor.Normalize(x, y);
        }

        var left = Read(s.LeftX, s.LeftY, e.LeftStickAs, p.LeftStick);
        var right = Read(s.RightX, s.RightY, e.RightStickAs, p.RightStick);

        return e.SwapSticks ? (right, left) : (left, right);
    }

    private static (double Left, double Right) Triggers(InputState s, DeviceProfile p)
    {
        var e = p.Emulation;

        double Read(byte raw, SourceButton button, TriggerSettings settings)
        {
            // Mapped to a key instead of the trigger.
            if (IsKey(e, button)) return 0;

            var value = e.ApplyTriggerProcessing ? StickProcessor.ProcessTrigger(raw, settings) : raw / 255.0;
            if (e.TriggerMode != TriggerOutputMode.Digital) return value;

            return value >= e.DigitalTriggerThreshold ? 1 : 0;
        }

        return (Read(s.L2, SourceButton.L2Digital, p.LeftTrigger), Read(s.R2, SourceButton.R2Digital, p.RightTrigger));
    }

    // The touchpad as the right stick: the offset of the finger from where it touched down.
    private (double x, double y) AddFinger((double x, double y) stick, InputState s, EmulationSettings e)
    {
        // Touchpad units for full speed.
        const double fullWay = 300;
        var finger = s.Touch0;
        if (finger.Active && s.IsFullReport)
        {
            if (!_touchWasActive)
            {
                _touchStartX = finger.X;
                _touchStartY = finger.Y;
            }

            if (e.Touchpad == TouchpadMode.RightStick)
            {
                var dx = (finger.X - _touchStartX) / fullWay * e.TouchpadSensitivity;
                var dy = (finger.Y - _touchStartY) / fullWay * e.TouchpadSensitivity;
                stick = (Math.Clamp(stick.x + dx, -1, 1), Math.Clamp(stick.y + dy, -1, 1));
            }
        }

        _touchWasActive = finger.Active;

        return stick;
    }

    // The touchpad as a mouse. Returns true if this mode is active.
    private bool MovePointer(InputState s, DeviceProfile p)
    {
        var e = p.Emulation;
        var isOn = e.Touchpad == TouchpadMode.Mouse || (p.Trackpad.Enabled && !e.TouchpadIsTaken);
        if (isOn)
        {
            _trackpad.Feed(s, p.Trackpad);
        }
        else if (_trackpadOn)
        {
            _trackpad.Release();
        }

        _trackpadOn = isOn;

        return isOn;
    }

    // Adds the rotation of the controller to the stick. gx: degrees per second. minimum: minimum deflection recognised
    // by the game.
    private static (double x, double y) AddGyro((double x, double y) stick, double gx, double gy, double minimum)
    {
        // Degrees per second.
        const double fullSpeed = 150;
        const double still = 0.002, slow = 0.01;
        var x = gx / fullSpeed;
        var y = gy / fullSpeed;
        var speed = Math.Sqrt(x * x + y * y);

        if (speed < still) return stick;

        // Skip the dead zone of the game, but fade in for tiny rotations. Input from the stick itself has already
        // passed the dead zone.
        var jump = Math.Max(0, minimum - Math.Sqrt(stick.x * stick.x + stick.y * stick.y)) * Math.Min(1, speed / slow);
        var k = 1 + jump / speed;
        return (Math.Clamp(stick.x + x * k, -1, 1), Math.Clamp(stick.y + y * k, -1, 1));
    }

    /// <summary>True in the "released" half of a turbo cycle while the button is held.</summary>
    public static bool IsReleasedByTurbo(ButtonMapping m, EmulationSettings e) =>
        m.Turbo && e.TurboIsOn && Environment.TickCount64 * Math.Max(1, e.TurboRateHz) * 2 / 1000 % 2 != 0;

    public static bool IsPadPress(SourceButton b) =>
        b is SourceButton.TouchpadClick or SourceButton.TouchpadLeftHalf or SourceButton.TouchpadRightHalf;

    private static bool IsKey(EmulationSettings e, SourceButton source)
    {
        foreach (var m in e.Mappings)
        {
            if (m.Source == source) return m.Target == VirtualButton.Keyboard;
        }

        return false;
    }

    public static Buttons Bit(SourceButton b) => b switch
    {
        SourceButton.Cross => Buttons.Cross,
        SourceButton.Circle => Buttons.Circle,
        SourceButton.Square => Buttons.Square,
        SourceButton.Triangle => Buttons.Triangle,
        SourceButton.L1 => Buttons.L1,
        SourceButton.R1 => Buttons.R1,
        SourceButton.L2Digital => Buttons.L2,
        SourceButton.R2Digital => Buttons.R2,
        SourceButton.L3 => Buttons.L3,
        SourceButton.R3 => Buttons.R3,
        SourceButton.Create => Buttons.Create,
        SourceButton.Options => Buttons.Options,
        SourceButton.PS => Buttons.PS,
        SourceButton.TouchpadClick or SourceButton.TouchpadLeftHalf
            or SourceButton.TouchpadRightHalf => Buttons.Touchpad,
        SourceButton.Mute => Buttons.Mute,
        SourceButton.DPadUp => Buttons.DPadUp,
        SourceButton.DPadDown => Buttons.DPadDown,
        SourceButton.DPadLeft => Buttons.DPadLeft,
        SourceButton.DPadRight => Buttons.DPadRight,
        SourceButton.LeftFn => Buttons.LeftFn,
        SourceButton.RightFn => Buttons.RightFn,
        SourceButton.LeftPaddle => Buttons.LeftPaddle,
        SourceButton.RightPaddle => Buttons.RightPaddle,
        _ => Buttons.None,
    };

    public static bool IsSourcePressed(SourceButton b, InputState s)
    {
        if (!s.IsPressed(Bit(b))) return false;
        if (b is not (SourceButton.TouchpadLeftHalf or SourceButton.TouchpadRightHalf)) return true;

        var left = !s.Touch0.Active || s.Touch0.X < InputState.TouchpadWidth / 2;
        return left == (b == SourceButton.TouchpadLeftHalf);
    }

    public void ReleaseMouse() => _trackpad.Release();
}
