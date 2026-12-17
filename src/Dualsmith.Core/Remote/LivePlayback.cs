// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.Remote;

/// <summary>
/// Smooth playback of the live state. Wi-Fi delivers messages in bursts, so they are shown with a small adaptive delay
/// and interpolated using the controller's timestamps. Times are in seconds.
/// </summary>
public sealed class LivePlayback
{
    private const double MaxDelay = 0.1, Spare = 0.004;
    // How long a network delay affects the estimate.
    private const double Forget = 3;
    // Per second, more than the difference between two quartz clocks.
    private const double Drift = 0.001;
    // Maximum rate of change of the delay, which is not noticeable.
    private const double Later = 0.3, Sooner = 0.05;
    private const int Max = 64;

    private readonly object _lock = new();
    private readonly List<(double Time, LiveState State)> _states = [];
    private double _arrived, _min, _need, _shift = double.NaN, _asked, _played = double.MinValue;

    /// <summary>Current playback delay relative to the fastest message.</summary>
    public double Delay { get { lock (_lock) return double.IsNaN(_shift) ? 0 : _shift - _min; } }

    /// <summary>Call when another controller is shown.</summary>
    public void Clear()
    {
        lock (_lock)
        {
            _states.Clear();
            _need = 0;
            _shift = double.NaN;
            _played = double.MinValue;
        }
    }

    public void Add(LiveState state, double now)
    {
        lock (_lock)
        {
            if (_states.Count == 0)
            {
                _arrived = now;
                _min = now;
                _states.Add((0, state));

                return;
            }

            var (time, last) = _states[^1];
            var passed = now - _arrived;
            _arrived = now;
            var step = passed;

            if (state.Input.IsFullReport && last.Input.IsFullReport)
            {
                step = unchecked(state.Input.SensorTimestamp - last.Input.SensorTimestamp) / 3_000_000.0;
                if (step > passed + 2)
                {
                    // The other clock was restarted.
                    step = passed;
                }
            }

            if (step <= 0)
            {
                // Same report, but the light may have changed.
                _states[^1] = (time, state);
                return;
            }

            time += step;
            _states.Add((time, state));

            if (_states.Count > Max)
            {
                _states.RemoveAt(0);
            }

            _min = Math.Min(_min + Drift * passed, now - time);
            var need = step + (now - time - _min);
            // Not displayed for a while.
            if (step > 0.3) return;
            _need = need > _need ? need : _need + (need - _need) * Math.Min(passed / Forget, 1);
        }
    }

    /// <param name="now">Same clock as in <see cref="Add"/>.</param>
    public LiveState? At(double now)
    {
        lock (_lock)
        {
            if (_states.Count == 0) return null;

            var wanted = _min + Math.Min(_need + Spare, MaxDelay);
            var passed = Math.Clamp(now - _asked, 0, 0.1);
            _asked = now;

            if (double.IsNaN(_shift) || Math.Abs(wanted - _shift) > 0.3)
            {
                _shift = wanted;
            }
            else
            {
                _shift += Math.Clamp(wanted - _shift, -Sooner * passed, Later * passed);
            }

            // Never go back in time.
            _played = Math.Max(_played, Math.Min(now - _shift, _states[^1].Time));

            while (_states.Count > 1 && _states[1].Time <= _played)
            {
                _states.RemoveAt(0);
            }

            var (start, a) = _states[0];
            if (_states.Count == 1 || _played <= start) return a;

            var (end, b) = _states[1];
            return Interpolate(a, b, (float)((_played - start) / (end - start)));
        }
    }

    // Buttons and other values that cannot be interpolated are taken from a.
    private static LiveState Interpolate(LiveState a, LiveState b, float part)
    {
        byte Mix(byte x, byte y) => (byte)MathF.Round(x + (y - x) * part);

        TouchPoint Move(TouchPoint x, TouchPoint y) => x.Active && y.Active && x.Id == y.Id
            ? x with { X =
                (ushort)MathF.Round(x.X + (y.X - x.X) * part), Y = (ushort)MathF.Round(x.Y + (y.Y - x.Y) * part) }
            : x;

        var s = a.Input.Copy();
        var t = b.Input;
        s.LeftX = Mix(s.LeftX, t.LeftX);
        s.LeftY = Mix(s.LeftY, t.LeftY);
        s.RightX = Mix(s.RightX, t.RightX);
        s.RightY = Mix(s.RightY, t.RightY);
        s.L2 = Mix(s.L2, t.L2);
        s.R2 = Mix(s.R2, t.R2);
        s.Touch0 = Move(s.Touch0, t.Touch0);
        s.Touch1 = Move(s.Touch1, t.Touch1);

        var output = a.Output;
        if (output.Length >= 48 && b.Output.Length == output.Length)
        {
            output = [.. output];
            for (var i = 45; i < 48; i++)
            {
                // The light bar.
                output[i] = Mix(output[i], b.Output[i]);
            }
        }

        return new LiveState(s, output, Quaternion.Slerp(a.Rotation, b.Rotation, part));
    }
}
