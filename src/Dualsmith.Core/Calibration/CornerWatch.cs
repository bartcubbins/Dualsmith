// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.Calibration;

public enum CornerStage { Push, LetGo, Done }

/// <summary>Target position of a stick for the drawing. 1 is the edge, down is positive.</summary>
/// <param name="Side">Target corner, -1..1 for each axis. Null for the centre.</param>
/// <param name="Middle">Resting position.</param>
/// <param name="Radius">Distance threshold: larger for corners, smaller for returning.</param>
public readonly record struct StickGoal((int X, int Y)? Side, (double X, double Y) Middle, double Radius)
{
    /// <summary>Outline of the corner area: outwards, along the edge and back.</summary>
    public (double X, double Y)[] Outline(int x, int y) =>
    [
        (Middle.X + x * Radius, Middle.Y),
        (Middle.X, Middle.Y + y * Radius),
        (Middle.X, y * Math.Sqrt(1 - Middle.X * Middle.X)),
        (x * Math.Sqrt(1 - Middle.Y * Middle.Y), Middle.Y)
    ];
}

/// <summary>
/// Detects whether a stick was pushed into a corner and released. Only used for guidance, since the controller measures
/// by itself. Uncalibrated sticks can report anything, so distances are relative to the resting position.
/// </summary>
public sealed class CornerWatch
{
    private const double Pushed = 0.5, Back = 0.3;
    // Above the noise of a worn stick, otherwise it would never count as resting.
    private const double NoiseLimit = 0.06;
    private const int StillReports = 75, RestReports = 20;

    private (int X, int Y) _corner;
    private (double X, double Y) _stood;
    private (double X, double Y)? _rest;
    private int _still;

    public CornerStage Stage { get; private set; }

    /// <summary>The stick is pushed into the wrong corner.</summary>
    public bool IsWrongWay { get; private set; }

    public StickGoal? Goal => Stage switch
    {
        CornerStage.Push => new(_corner, Middle, Pushed),
        CornerStage.LetGo => new(null, Middle, Back),
        _ => null
    };

    // A stick that is held from the start is not at rest.
    private (double X, double Y) Middle =>
        _rest is { } rest && rest.X * rest.X + rest.Y * rest.Y < Back * Back ? rest : (0, 0);

    /// <param name="x">-1 = left, 1 = right.</param>
    /// <param name="y">-1 = up, 1 = down.</param>
    /// <param name="isFirst">
    /// True if the resting position is still unknown. Later it is known, even if the stick is already moving to the
    /// next corner.
    /// </param>
    public void Begin(int x, int y, bool isFirst = true)
    {
        _corner = (x, y);
        _still = 0;
        Stage = CornerStage.Push;
        IsWrongWay = false;

        if (isFirst)
        {
            _rest = null;
        }
    }

    public void Feed(double x, double y)
    {
        var moved = Math.Abs(x - _stood.X) > NoiseLimit || Math.Abs(y - _stood.Y) > NoiseLimit;
        if (moved)
        {
            _stood = (x, y);
        }

        _still = moved ? 0 : _still + 1;

        // The stick may have been held at the start, so a resting position closer to the centre replaces the first one.
        var rest = _rest ??= (x, y);
        if (_still >= RestReports && x * x + y * y < rest.X * rest.X + rest.Y * rest.Y)
        {
            _rest = rest = (x, y);
        }

        var dx = x - rest.X;
        var dy = y - rest.Y;

        var far = Math.Sqrt(dx * dx + dy * dy);

        var isThere = far > Pushed && dx * _corner.X > 0 && dy * _corner.Y > 0;
        if (isThere)
        {
            Stage = CornerStage.LetGo;
            _still = 0;
        }

        IsWrongWay = !isThere && Stage == CornerStage.Push && far > Pushed;

        if (Stage == CornerStage.LetGo && far <= Back && _still >= StillReports)
        {
            Stage = CornerStage.Done;
        }
    }
}
