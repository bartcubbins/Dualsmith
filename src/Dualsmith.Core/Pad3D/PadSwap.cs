// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;

namespace Dualsmith.Pad3D;

/// <summary>Position of a controller in the picture.</summary>
/// <param name="Middle">From the top left corner.</param>
/// <param name="Scale">1 = size of the main controller.</param>
public readonly record struct PadPlace(Vector2 Middle, float Scale, float Opacity);

/// <summary>
/// Animation that swaps two controllers. They pass each other side by side, the incoming one in front.
/// </summary>
/// <param name="front">Position of the selected controller.</param>
/// <param name="behind">Position of the other one.</param>
public sealed class PadSwap(PadPlace front, PadPlace behind)
{
    public const double Seconds = 0.75;

    // The height of the arc, relative to the distance. Small, so that the movement is almost horizontal.
    private const float Arc = 0.08f;
    // How far the incoming controller is ahead of the outgoing one in size. 1 = both at the same time.
    private const float Depth = 1.6f;
    // Maximum rotation on the way, in radians.
    private const float Turn = 0.55f;
    // The outgoing controller has faded after this part of the animation.
    private const float FadeEnds = 0.4f;

    private float _way;

    public bool IsOver { get; private set; }

    /// <summary>Progress of the swap, 0..1.</summary>
    public float Way => _way;

    /// <summary>Extra rotation of the new controller. The old one turns the opposite way.</summary>
    public float Yaw => Turn * MathF.Sin(MathF.PI * _way) * (behind.Middle.X < front.Middle.X ? -1 : 1);

    public void Step(double seconds)
    {
        var t = (float)Math.Clamp(seconds / Seconds, 0, 1);
        // Ease in and out.
        _way = t < 0.5f ? 4 * t * t * t : 1 - MathF.Pow(2 - 2 * t, 3) / 2;
        IsOver = t >= 1;
    }

    public PadPlace Coming => At(_way, 1);
    public PadPlace Going => At(1 - _way, -1);

    // near: 0 = background, 1 = foreground.
    // side: 1 = passes below if the background position is above the centre, -1 = opposite side.
    private PadPlace At(float near, int side)
    {
        var middle = Vector2.Lerp(behind.Middle, front.Middle, near);
        var down = behind.Middle.Y <= front.Middle.Y ? 1 : -1;
        middle.Y += side * down * Arc * front.Middle.Y * MathF.Sin(MathF.PI * near);

        var size = side > 0 ? 1 - MathF.Pow(1 - near, Depth) : MathF.Pow(near, Depth);
        var scale = front.Scale * MathF.Pow(behind.Scale / front.Scale, 1 - size);
        // The incoming controller becomes opaque quickly, otherwise the other one would shine through.
        var clear = MathF.Min(near / (side > 0 ? FadeEnds / 10 : FadeEnds), 1);

        return new PadPlace(middle, scale, behind.Opacity + (front.Opacity - behind.Opacity) * clear);
    }
}
