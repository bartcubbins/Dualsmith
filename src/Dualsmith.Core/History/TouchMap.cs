// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.History;

/// <summary>Tracks which areas of the touchpad have been touched, to find dead spots.</summary>
public sealed class TouchMap
{
    public const int Columns = 12, Rows = 6;

    // Fingers can hardly reach the rounded corners.
    private const int MayMiss = 4;

    private readonly bool[] _fields = new bool[Columns * Rows];
    private TouchPoint _first, _second;

    public bool Felt(int column, int row) => _fields[row * Columns + column];

    /// <summary>Covered area, 0..1. Counts as complete when only the corners are missing.</summary>
    public double Share => Math.Min(1, _fields.Count(f => f) / (double)(Columns * Rows - MayMiss));

    /// <summary>Called on the input thread.</summary>
    public void Feed(InputState s)
    {
        if (!s.IsFullReport) return;

        Move(ref _first, s.Touch0);
        Move(ref _second, s.Touch1);
    }

    private void Move(ref TouchPoint before, TouchPoint now)
    {
        if (now.Active)
        {
            // A fast swipe skips cells between two reports.
            var from = before.Active && before.Id == now.Id ? before : now;
            var steps = Math.Max(Math.Abs(now.X - from.X), Math.Abs(now.Y - from.Y)) / 60 + 1;
            for (var i = 1; i <= steps; i++)
            {
                Mark(from.X + (now.X - from.X) * i / steps, from.Y + (now.Y - from.Y) * i / steps);
            }
        }

        before = now;
    }

    private void Mark(int x, int y) =>
        _fields[Math.Clamp(y * Rows / InputState.TouchpadHeight, 0, Rows - 1) * Columns + Math.Clamp(
            x * Columns / InputState.TouchpadWidth, 0, Columns - 1)] = true;
}
