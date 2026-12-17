// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.Emulation;

/// <summary>Navigation commands for the app window.</summary>
public enum PadStep { None, NextPage, PreviousPage, Leave }

/// <summary>
/// Translates controller input to the gamepad keys Windows uses for focus navigation. Handles key repeat, which Windows
/// only does for keyboards.
/// </summary>
public sealed class PadNavigator(Action<int, bool> key)
{
    public const int A = 0xC3, B = 0xC4, Up = 0xCB, Down = 0xCC, Left = 0xCD, Right = 0xCE;

    private const double
        RepeatAfter = 0.4,
        RepeatEvery = 0.11,
        LeaveSeconds = 1,
        Tilted = 0.6,
        Released = 0.4,
        Edge = 0.2;

    private static readonly (Buttons Button, int Key)[] Keys =
        [
            (Buttons.Cross, A), (Buttons.Circle, B), (Buttons.DPadUp, Up), (Buttons.DPadDown, Down),
            (Buttons.DPadLeft, Left),
            (Buttons.DPadRight, Right)
        ];

    // Currently pressed key.
    private int _held;
    private double _repeatAt, _circleSince, _now;
    // Current direction of the left stick.
    private int _tilt;
    private bool _circle;
    // Ignores buttons already held when the window is activated.
    private Buttons _before = (Buttons)uint.MaxValue;

    /// <summary>Progress of the long press that leaves a page, 0..1.</summary>
    public double Leaving => _circle ? Math.Clamp((_now - _circleSince) / LeaveSeconds, 0, 1) : 0;

    /// <param name="testing">The page uses all buttons. Only holding circle leaves it.</param>
    /// <param name="sticks">The sticks are available for navigation.</param>
    public PadStep Feed(InputState s, double now, bool testing, bool sticks)
    {
        var fresh = s.Buttons & ~_before;
        _before = s.Buttons;
        _now = now;

        if (s.IsPressed(Buttons.PS))
        {
            // Buttons pressed together with PS are shortcuts.
            ReleaseHeld();
            _circle = false;
            return PadStep.None;
        }

        if (testing)
        {
            ReleaseHeld();
            if ((fresh & Buttons.Circle) != 0)
            {
                _circle = true;
                _circleSince = now;
            }

            if (!s.IsPressed(Buttons.Circle))
            {
                _circle = false;
            }

            if (!_circle || now - _circleSince < LeaveSeconds) return PadStep.None;

            _circle = false;
            return PadStep.Leave;
        }

        _circle = false;
        var tilt = sticks ? Tilt(s) : 0;
        var turned = tilt != _tilt;
        _tilt = tilt;

        foreach (var (button, code) in Keys)
        {
            if ((fresh & button) != 0)
            {
                Press(code, now);
            }
        }

        if (turned && tilt != 0)
        {
            Press(tilt, now);
        }

        if (_held != 0 && _held != tilt && !Keys.Any(k => k.Key == _held && s.IsPressed(k.Button)))
        {
            ReleaseHeld();
        }

        // Do not repeat presses of a button.
        if (_held is >= Up and <= Right && now >= _repeatAt)
        {
            _repeatAt = now + RepeatEvery;
            key(_held, true);
        }

        return (fresh & Buttons.R1) != 0 ? PadStep.NextPage
            : (fresh & Buttons.L1) != 0 ? PadStep.PreviousPage
            : PadStep.None;
    }

    /// <summary>Scroll speed, -1..1, positive scrolls down.</summary>
    public static double Scroll(InputState s)
    {
        var y = (s.RightY - 127.5) / 127.5;
        var far = Math.Clamp((Math.Abs(y) - Edge) / (1 - Edge), 0, 1);
        return Math.Sign(y) * far * far;
    }

    /// <summary>Call when the window loses focus.</summary>
    public void Stop()
    {
        ReleaseHeld();
        _tilt = 0;
        _circle = false;
        _before = (Buttons)uint.MaxValue;
    }

    private void Press(int code, double now)
    {
        ReleaseHeld();
        _held = code;
        _repeatAt = now + RepeatAfter;
        key(code, true);
    }

    private void ReleaseHeld()
    {
        if (_held != 0)
        {
            key(_held, false);
        }

        _held = 0;
    }

    private int Tilt(InputState s)
    {
        var x = (s.LeftX - 127.5) / 127.5;
        var y = (s.LeftY - 127.5) / 127.5;
        var far = Math.Max(Math.Abs(x), Math.Abs(y));
        if (far < (_tilt == 0 ? Tilted : Released)) return 0;

        return Math.Abs(x) > Math.Abs(y) ? (x > 0 ? Right : Left)
            : y > 0 ? Down
            : Up;
    }
}
