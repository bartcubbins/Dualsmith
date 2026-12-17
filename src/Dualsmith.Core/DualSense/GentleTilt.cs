// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;

namespace Dualsmith.Core.DualSense;

/// <summary>
/// Subtle tilt based on the motion of the controller. Always returns to the centre, so orientation and drift do not
/// matter.
/// </summary>
/// <param name="full">Do not damp the movement, only return to the centre.</param>
public sealed class GentleTilt(bool full = false)
{
    public const float MaxDegrees = 8;
    private const float Max = MaxDegrees * MathF.PI / 180, Part = 0.3f, ReturnSeconds = 4, SmoothSeconds = 0.12f;
    private Quaternion? _rest;
    private Quaternion _shown = Quaternion.Identity;

    /// <param name="orientation">Orientation of the controller in any reference frame.</param>
    /// <param name="passed">Seconds since the last call.</param>
    public Quaternion Step(Quaternion orientation, float passed)
    {
        // Slowly adapts the centre to the way the controller is held.
        var rest = Quaternion.Slerp(_rest ?? orientation, orientation, 1 - MathF.Exp(-passed / ReturnSeconds));
        _rest = rest;

        var turn = Quaternion.Normalize(Quaternion.Inverse(rest) * orientation);
        if (turn.W < 0)
        {
            // Wraps around.
            turn = -turn;
        }

        var axis = new Vector3(turn.X, turn.Y, turn.Z);
        var length = axis.Length();
        var target = Quaternion.Identity;

        if (length > 1e-5f)
        {
            var angle = 2 * MathF.Atan2(length, turn.W);
            target = full
                ? turn
                : Quaternion.CreateFromAxisAngle(axis / length, Max * MathF.Tanh(angle * Part / Max));
        }

        return _shown = Quaternion.Slerp(
            _shown, target, 1 - MathF.Exp(-passed / (full ? SmoothSeconds / 4 : SmoothSeconds)));
    }
}
