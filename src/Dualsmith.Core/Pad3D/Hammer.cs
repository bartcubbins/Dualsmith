// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;

namespace Dualsmith.Pad3D;

/// <summary>
/// Hammer for <see cref="Secret.Forge"/>. It has no model, the shader calculates its shape. See Hammer.frag and HammerPS
/// in Pad.hlsl.
/// </summary>
public static class Hammer
{
    private const float
        Raised = 0.42f,     // radians
        Size = 0.23f,       // of the head, see Sparks.GetScale
        Fall = 0.22f,       // seconds
        Exposure = 1 / 70f, // seconds, for the motion blur
        Slow = 0.012f;      // radians during the exposure, not worth blurring

    private const int Exposures = 6;

    /// <summary>Shader constants.</summary>
    /// <param name="Place">Position of the face in pixels, scale and size of the head.</param>
    /// <param name="Swing">Angle in radians, heat, opacity and number of exposures.</param>
    /// <param name="Before">Position and angle at the start of the exposure.</param>
    public readonly record struct Look(Vector4 Place, Vector4 Swing, Vector4 Before);

    /// <summary>Null while there is no hammer.</summary>
    public static Look? Get(PadPose pose, int width, int height)
    {
        if (pose.Trick is not { HasHammer: true } trick) return null;

        var (angle, place, opacity, heat) = GetState(trick.Blows, trick.Time);
        if (opacity <= 0) return null;

        var size = new Vector2(width, height);
        var (angleBefore, placeBefore, _, _) = GetState(trick.Blows, trick.Time - Exposure);
        var count = MathF.Abs(angle - angleBefore) > Slow ? Exposures : 1;
        return new Look(
            new Vector4(pose.InPicture(place, size), Sparks.GetScale(pose, size), Size),
            new Vector4(angle, heat, opacity, count),
            new Vector4(pose.InPicture(placeBefore, size), angleBefore, 0));
    }

    private static (float Angle, Vector3 Place, float Opacity, float Heat) GetState(IReadOnlyList<Blow> blows, float t)
    {
        var next = blows.FirstOrDefault(b => t < b.At);
        var last = blows.LastOrDefault(b => t >= b.At);
        var since = t - (last?.At ?? 0);
        var heat = 0.35f + (last == null ? 0 : 1.4f * MathF.Exp(-since * 7));

        if (next == null)
        {
            // Leaves after the last blow.
            return (Raised * Ease(0, 0.5f, since), last!.Place, 1 - Ease(0.2f, 0.5f, since), heat);
        }

        var fallen = Math.Clamp(1 - (next.At - t) / Fall, 0, 1);
        var falling = Raised * (1 - fallen * fallen);
        if (last == null) return (falling, next.Place, Ease(next.At - 0.8f, next.At - 0.4f, t), heat);

        // Rises and moves to the next place.
        var way = Ease(0, next.At - last.At - Fall, since);
        return (falling * way, Vector3.Lerp(last.Place, next.Place, way), 1, heat);

        static float Ease(float from, float to, float at) => SecretPlays.SmoothStep(from, to, at);
    }
}
