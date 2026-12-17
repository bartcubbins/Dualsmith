// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Core.DualSense;

namespace Dualsmith.Pad3D;

/// <summary>Spring simulation for the pompom of <see cref="PadHat"/>.</summary>
public sealed class HatSway
{
    private const float
        Pull = 95,      // spring stiffness
        Slows = 6.5f,   // damping: swings twice before it comes to rest
        Droops = 0.45f, // in centimetres, when the controller is tilted
        Shakes = 55,    // influence of the accelerometer, per g
        Max = 0.9f;     // maximum deflection in centimetres

    // The spring simulation needs small, constant steps.
    private const float StepSeconds = 1 / 240f;
    private const float RawPerG = 8192;

    private static readonly Vector3 Down = -Vector3.UnitY;

    // The direction of gravity for which the hat was modelled.
    private static readonly Vector3 UsualDown =
        Vector3.Transform(Down, Quaternion.Conjugate(PadOrbit.GetRestRotation(null)));

    // Position of the pompom in world space.
    private Vector3? _at;
    private Vector3 _speed;
    private Vector3? _usualPush;
    // Time left over from the last step, in seconds.
    private float _left;

    /// <param name="passed">Seconds since the last frame.</param>
    /// <param name="rotation">Rotation of the rendered controller.</param>
    /// <param name="s">Provides the acceleration, which also covers movement without rotation.</param>
    /// <returns>Displacement of the pompom in model space.</returns>
    public Vector3 Step(float passed, Quaternion rotation, InputState s)
    {
        var back = Quaternion.Conjugate(rotation);
        var place = PadHat.Tip + Droops * (Vector3.Transform(Down, back) - UsualDown);
        var goal = Vector3.Transform(place, rotation);
        var push = Vector3.Transform(Push(s, passed), rotation) * Shakes;
        var at = _at ?? goal;

        for (_left += passed; _left >= StepSeconds; _left -= StepSeconds)
        {
            _speed += (Pull * (goal - at) - Slows * _speed + push) * StepSeconds;
            at += _speed * StepSeconds;
        }

        _at = at;
        var far = Vector3.Transform(at, back) - PadHat.Tip;
        return far * Max / MathF.Sqrt(Max * Max + far.LengthSquared());
    }

    // Transient acceleration in g. The pompom moves against the controller.
    private Vector3 Push(InputState s, float passed)
    {
        if (!s.IsFullReport) return default;

        // Sensor axes to model axes.
        var now = new Vector3(s.AccelX, -s.AccelZ, s.AccelY) / RawPerG;
        var usual = Vector3.Lerp(_usualPush ?? now, now, 1 - MathF.Exp(-passed * 3));
        _usualPush = usual;
        return usual - now;
    }
}
