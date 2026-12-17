// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Emulation;

/// <summary>
/// Shortcuts with the PS button. Neither button is passed on to the game. A short press of PS alone reaches the game
/// with a small delay, once it is clear that no other button follows, or opens the app if configured.
/// </summary>
public sealed class PadShortcuts(Action<Shortcut> run, Action? open = null)
{
    private const double HoldSeconds = 1, TapSeconds = 0.08, RepeatAfter = 0.4, RepeatEvery = 0.12;

    private bool _held, _used, _passes, _started;
    private double _since, _tapUntil, _repeatAt;
    private Shortcut? _repeats;
    // Taken: hidden from the game until released.
    private Buttons _before, _taken;

    private static bool Repeats(PadAction a) =>
        a is PadAction.VolumeUp or PadAction.VolumeDown or PadAction.Brighter or PadAction.Darker;

    /// <summary>Processes a report and returns the state to pass on to the game.</summary>
    /// <param name="opens">A short press of PS has a function in the app.</param>
    public InputState Feed(InputState s, ShortcutSettings settings, bool opens = false)
    {
        if (!settings.Enabled && !opens)
        {
            IgnoreHeld(s.Buttons);
            return s;
        }

        var now = s.ReceivedTicks / (double)Stopwatch.Frequency;
        var ps = s.IsPressed(Buttons.PS);
        if (ps && !_held)
        {
            // PS also turns the controller on.
            _since = now;
            _used = opens && !_started;
            _passes = false;
            _tapUntil = 0;
        }
        else if (!ps && _held)
        {
            OnReleased(now, opens);
        }

        _started = true;
        _held = ps;
        _taken &= s.Buttons;

        if (ps)
        {
            RunPressed(s.Buttons & ~_before & ~Buttons.PS, settings, now);

            // A long press has a meaning in games and Steam.
            _passes |= !_used && now - _since >= HoldSeconds;
        }

        _before = s.Buttons;
        Repeat(now);

        var buttons = s.Buttons & ~_taken & ~Buttons.PS;
        if (_passes || now < _tapUntil)
        {
            buttons |= Buttons.PS;
        }

        if (buttons == s.Buttons) return s;

        var copy = s.Copy();
        copy.Buttons = buttons;
        return copy;
    }

    private void IgnoreHeld(Buttons pressed)
    {
        _started = true;
        _held = false;
        _used = false;
        _passes = false;
        _taken = Buttons.None;
        _repeats = null;
        _tapUntil = 0;
        _before = pressed;
    }

    // A short press of PS without another button opens the app, or is passed to the game with a delay.
    private void OnReleased(double now, bool opens)
    {
        var isTap = !_used && !_passes;
        _passes = false;
        if (!isTap) return;

        if (opens)
        {
            open?.Invoke();
        }
        else
        {
            _tapUntil = now + TapSeconds;
        }
    }

    // Pressed: buttons just pressed while PS is held.
    private void RunPressed(Buttons pressed, ShortcutSettings settings, double now)
    {
        if (pressed == Buttons.None) return;

        if (!settings.Enabled)
        {
            // A combination with another button may be meant for another program.
            _passes = true;
            return;
        }

        foreach (var item in settings.Items)
        {
            var bit = InputMapper.Bit(item.Button);
            if (item.Action == PadAction.None || (pressed & bit) == 0) continue;

            _used = true;
            _passes = false;
            _taken |= bit;
            _repeats = Repeats(item.Action) ? item : null;
            _repeatAt = now + RepeatAfter;
            run(item);
        }
    }

    // Volume and brightness repeat while the buttons are held.
    private void Repeat(double now)
    {
        if (_repeats is not { } again) return;

        if (!_held || (_taken & InputMapper.Bit(again.Button)) == 0)
        {
            _repeats = null;
        }
        else if (now >= _repeatAt)
        {
            _repeatAt = now + RepeatEvery;
            run(again);
        }
    }
}
