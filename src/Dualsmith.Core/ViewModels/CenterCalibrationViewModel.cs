// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;

namespace Dualsmith.ViewModels;

/// <summary>Manual centre calibration using the D-pad.</summary>
/// <param name="apply">
/// Receives the raw centre positions of the left and right stick. Nothing is changed before that.
/// </param>
public sealed class CenterCalibrationViewModel(
    StickSettings left, StickSettings right, Action<(double X, double Y), (double X, double Y)> apply)
{
    /// <summary>Maximum centre offset, 0..1 of the travel.</summary>
    public const double Limit = 0.3;
    /// <summary>Step per key press: 0.1% of the travel, the last digit shown.</summary>
    public const double Step = Middle / 1000;

    private const double Middle = 127.5;
    // Smoothing factor for new reports.
    private const double Share = 0.02;

    private readonly Lock _feeding = new();
    private readonly (double X, double Y)[] _centers = [(Middle, Middle), (Middle, Middle)];
    // Smoothed resting positions.
    private (double X, double Y)[]? _rest;
    private readonly DpadKeys _keys = new();

    public bool IsRunning { get; private set; }

    /// <summary>Stick moved by the D-pad, 0 = left, 1 = right.</summary>
    public int Chosen { get; private set; }

    /// <summary>Raw position used as the centre.</summary>
    internal (double X, double Y) GetCenter(int stick) => _centers[stick];

    /// <summary>Starts from the current centres.</summary>
    public void Start()
    {
        using var hold = _feeding.EnterScope();

        static (double, double) GetOffset(StickSettings s) =>
            s.Calibration.IsCalibrated ? (s.Calibration.CenterX, s.Calibration.CenterY) : (Middle, Middle);

        _centers[0] = GetOffset(left);
        _centers[1] = GetOffset(right);
        _rest = null;
        _keys.Start();
        Chosen = 0;
        IsRunning = true;
    }

    public void Cancel() => IsRunning = false;

    public void Choose(int stick) => Chosen = stick;

    /// <summary>Moves the centre of a stick by a number of steps. Down is positive.</summary>
    public void Move(int stick, int right, int down)
    {
        if (!IsRunning) return;

        // The dot shows the stick relative to the centre, so the centre moves in the opposite direction.
        var (x, y) = _centers[stick];
        _centers[stick] = Near(x - right * Step, y - down * Step);
    }

    /// <summary>Handles held buttons with auto-repeat.</summary>
    /// <param name="time">Current time in seconds.</param>
    public void SetHeld(Buttons held, double time)
    {
        var (fresh, right, down) = _keys.GetSteps(held, time);

        if ((fresh & Buttons.L1) != 0)
        {
            Chosen = 0;
        }

        if ((fresh & Buttons.R1) != 0)
        {
            Chosen = 1;
        }

        Move(Chosen, right, down);
    }

    /// <summary>Uses the current resting position of both sticks.</summary>
    public void UseRestPosition()
    {
        using var hold = _feeding.EnterScope();
        if (!IsRunning || _rest is not { } rest) return;

        for (var i = 0; i < 2; i++)
        {
            _centers[i] = Near(rest[i].X, rest[i].Y);
        }
    }

    /// <summary>Stick position relative to the chosen centre, -1..1.</summary>
    public (double X, double Y) GetTilt(int stick, InputState s)
    {
        var (x, y) = stick == 0 ? (s.LeftX, s.LeftY) : (s.RightX, s.RightY);
        return ((x - _centers[stick].X) / Middle, (y - _centers[stick].Y) / Middle);
    }

    public void Finish()
    {
        if (!IsRunning) return;

        IsRunning = false;
        apply(_centers[0], _centers[1]);
    }

    /// <summary>Called on the input thread for every report.</summary>
    public void Feed(InputState s)
    {
        if (!IsRunning) return;

        using var hold = _feeding.EnterScope();
        _rest ??= [(s.LeftX, s.LeftY), (s.RightX, s.RightY)];

        static (double, double) Smooth((double X, double Y) old, byte x, byte y) =>
            (old.X + (x - old.X) * Share, old.Y + (y - old.Y) * Share);

        _rest[0] = Smooth(_rest[0], s.LeftX, s.LeftY);
        _rest[1] = Smooth(_rest[1], s.RightX, s.RightY);
    }

    private static (double, double) Near(double x, double y)
    {
        const double far = Limit * Middle;
        return (Math.Clamp(x, Middle - far, Middle + far), Math.Clamp(y, Middle - far, Middle + far));
    }
}
