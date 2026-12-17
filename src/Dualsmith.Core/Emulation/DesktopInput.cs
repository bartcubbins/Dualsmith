// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Emulation;

/// <summary>Receives simulated key presses. Replaced in tests.</summary>
public interface IKeyOutput
{
    /// <param name="code">See <see cref="KeyStroke.Code"/>. Wheel notches are pressed but never released.</param>
    void Key(int code, bool down);

    /// <summary>Presses and releases the key.</summary>
    void Tap(KeyStroke key)
    {
        if (key.Code == 0) return;

        var all = DesktopInput.Codes(key);
        foreach (var c in all)
        {
            Key(c, true);
        }

        foreach (var c in all.Reverse())
        {
            Key(c, false);
        }
    }
}

/// <summary>
/// Maps the controller to keyboard and mouse: buttons to keys, sticks to WASD or the pointer, gyroscope to the mouse.
/// Works with and without emulation. Runs on the input thread.
/// </summary>
public sealed class DesktopInput(IKeyOutput keys, IMouseOutput mouse)
{
    // In seconds, like the key repeat of a keyboard.
    private const double RepeatAfter = 0.4, RepeatEvery = 0.033;

    // The deflection at which a stick presses its keys, and at which it releases them. The hysteresis prevents
    // flickering.
    private const double PressStick = 0.45, LetGoStick = 0.35;

    // Sine of 22.5 degrees: eight equal directions.
    private const double Diagonal = 0.38;

    // At full deflection: pixels and wheel units per second.
    private const double PointerSpeed = 1400, WheelSpeed = 2400;

    // Prevents stick drift from moving the pointer.
    private const double DeadStick = 0.08;

    // A full notch is 120. A quarter scrolls smoothly.
    private const int WheelStep = 30;

    // Windows virtual key codes.
    private const int Shift = 0x10, Ctrl = 0x11, Alt = 0x12, Win = 0x5B;
    private const int LeftArrow = 0x25, UpArrow = 0x26, RightArrow = 0x27, DownArrow = 0x28;

    // Mouse counts per degree of rotation.
    private const double PerDegree = 12;

    private readonly Lock _lock = new();
    private readonly GyroAim _gyro = new();
    private readonly List<int> _down = [], _wanted = [];
    // Last pressed key, 0 = none.
    private int _repeat;
    private double _repeatAt, _last;
    private double _moveX, _moveY, _wheelX, _wheelY;
    private bool _leftMoves, _rightMoves;
    private bool _busy;

    /// <summary>Modifiers first, then the key itself.</summary>
    public static int[] Codes(KeyStroke key)
    {
        var m = key.Modifiers;
        return
        [
            .. m.HasFlag(KeyModifiers.Win) ? [Win] : (int[])[],
            .. m.HasFlag(KeyModifiers.Ctrl) ? [Ctrl] : (int[])[],
            .. m.HasFlag(KeyModifiers.Alt) ? [Alt] : (int[])[],
            .. m.HasFlag(KeyModifiers.Shift) ? [Shift] : (int[])[],
            key.Code,
        ];
    }

    /// <summary>True if any setting maps to keys or the mouse.</summary>
    public static bool IsNeeded(EmulationSettings e) =>
        e.LeftStickAs != StickTarget.Game
            || e.RightStickAs != StickTarget.Game
            || e.Gyro == GyroMode.Mouse
            || e.Mappings.Exists(m => m.Target == VirtualButton.Keyboard);

    /// <param name="padIsMouse">The touchpad controls the pointer, so its click is already a mouse button.</param>
    public void Feed(InputState s, DeviceProfile p, ImuCalibration? imu, bool padIsMouse)
    {
        var e = p.Emulation;
        if (!IsNeeded(e))
        {
            Release();
            return;
        }

        lock (_lock)
        {
            _busy = true;
            var now = s.ReceivedTicks / (double)Stopwatch.Frequency;
            // The pointer must not jump after a gap.
            var dt = Math.Clamp(now - _last, 0.0005, 0.05);
            _last = now;
            _wanted.Clear();

            Stick(s.LeftX, s.LeftY, p.LeftStick, e, e.LeftStickAs, ref _leftMoves, dt);
            Stick(s.RightX, s.RightY, p.RightStick, e, e.RightStickAs, ref _rightMoves, dt);

            if (e.Gyro == GyroMode.Mouse)
            {
                var (x, y, seconds) = _gyro.Feed(s, e, p.Gyro.Bias, imu);
                _moveX += x * seconds * PerDegree;
                _moveY += y * seconds * PerDegree;
            }

            foreach (var m in e.Mappings)
            {
                if (m.Target != VirtualButton.Keyboard || m.Key.Code == 0) continue;
                if (padIsMouse && InputMapper.IsPadPress(m.Source)) continue;

                if (!InputMapper.IsSourcePressed(m.Source, s) || InputMapper.IsReleasedByTurbo(m, e))
                {
                    continue;
                }

                foreach (var code in Codes(m.Key))
                {
                    RequestKey(code);
                }
            }

            ApplyKeys(now);
            Point();
        }
    }

    private void RequestKey(int code)
    {
        if (!_wanted.Contains(code))
        {
            _wanted.Add(code);
        }
    }

    private void Stick(
        byte rawX,
        byte rawY,
        StickSettings settings,
        EmulationSettings e,
        StickTarget target,
        ref bool moves,
        double dt)
    {
        if (target == StickTarget.Game) return;

        var (x, y) = e.ApplyStickProcessing
            ? StickProcessor.Process(rawX, rawY, settings)
            : StickProcessor.Normalize(rawX, rawY);
        var length = Math.Sqrt(x * x + y * y);

        if (target is StickTarget.Wasd or StickTarget.Arrows)
        {
            moves = length > (moves ? LetGoStick : PressStick);
            if (!moves) return;

            var (left, up, right, down) = target == StickTarget.Wasd
                // Letters are their own key codes.
                ? ('A', 'W', 'D', 'S')
                : (LeftArrow, UpArrow, RightArrow, DownArrow);
            if (y / length < -Diagonal)
            {
                RequestKey(up);
            }

            if (y / length > Diagonal)
            {
                RequestKey(down);
            }

            if (x / length < -Diagonal)
            {
                RequestKey(left);
            }

            if (x / length > Diagonal)
            {
                RequestKey(right);
            }

            return;
        }

        if (length < DeadStick) return;

        // Quadratic response: precise near the centre and fast at the edge.
        var speed = Math.Min(1, (length - DeadStick) / (1 - DeadStick));
        speed = speed * speed * e.StickPointerSpeed * dt / length;

        if (target == StickTarget.Pointer)
        {
            _moveX += x * speed * PointerSpeed;
            _moveY += y * speed * PointerSpeed;
        }
        else
        {
            _wheelX += x * speed * WheelSpeed;
            _wheelY -= y * speed * WheelSpeed;
        }
    }

    private void ApplyKeys(double now)
    {
        for (var i = _down.Count - 1; i >= 0; i--)
        {
            var code = _down[i];
            if (_wanted.Contains(code)) continue;

            Send(code, false);
            _down.RemoveAt(i);

            if (code == _repeat)
            {
                _repeat = 0;
            }
        }

        foreach (var code in _wanted)
        {
            if (_down.Contains(code)) continue;

            _down.Add(code);
            Send(code, true);
            if (IsModifier(code)) continue;

            _repeat = code;
            _repeatAt = now + RepeatAfter;
        }

        // Windows only repeats keys of physical keyboards.
        if (_repeat == 0 || IsMouseButton(_repeat) || now < _repeatAt) return;

        _repeatAt = now + RepeatEvery;
        keys.Key(_repeat, true);
    }

    private void Send(int code, bool down)
    {
        if (down || !IsWheel(code))
        {
            keys.Key(code, down);
        }
    }

    private static bool IsModifier(int code) => code is Shift or Ctrl or Alt or Win;

    // Left, right, middle, back and forward. 3 is a key, Ctrl + Break.
    private static bool IsMouseButton(int code) => code is 1 or 2 or 4 or 5 or 6;

    private static bool IsWheel(int code) => code is KeyStroke.WheelUp or KeyStroke.WheelDown;

    private void Point()
    {
        // Only whole pixels can be sent, so carry over the remainder.
        int x = (int)_moveX, y = (int)_moveY;
        if (x != 0 || y != 0)
        {
            mouse.Move(x, y);
        }

        _moveX -= x;
        _moveY -= y;

        int up = (int)(_wheelY / WheelStep) * WheelStep, right = (int)(_wheelX / WheelStep) * WheelStep;
        if (up != 0)
        {
            mouse.Wheel(up);
        }

        if (right != 0)
        {
            mouse.WheelSideways(right);
        }

        _wheelY -= up;
        _wheelX -= right;
    }

    /// <summary>Releases all keys, for example when the controller disconnects.</summary>
    public void Release()
    {
        lock (_lock)
        {
            if (!_busy) return;

            _busy = false;
            for (var i = _down.Count - 1; i >= 0; i--)
            {
                Send(_down[i], false);
            }

            _down.Clear();
            _repeat = 0;
            _moveX = _moveY = _wheelX = _wheelY = 0;
            _leftMoves = _rightMoves = false;
        }
    }
}
