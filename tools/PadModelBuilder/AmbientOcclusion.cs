// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;

/// <summary>Calculates ambient occlusion, which is stored per vertex because it never changes.</summary>
sealed class AmbientOcclusion(IEnumerable<Piece> pieces)
{
    private const int Rays = 160;

    // The maximum distance of an occluder, in centimetres.
    private const float Far = 1.6f;

    // Rays start slightly above the surface to avoid self-intersection.
    private const float Above = 0.012f;

    // In radians. Distributes the points of a spiral evenly.
    private const float GoldenAngle = 2.39996f;

    // Transparent plastic does not occlude.
    private readonly RayTree _tree = new([.. pieces.Where(p => !p.IsClear).SelectMany(p => p.Triangles)]);

    /// <returns>0 = fully occluded, 1 = open.</returns>
    public float At(Vector3 point, Vector3 normal)
    {
        var side = Vector3.Normalize(
            Vector3.Cross(normal, MathF.Abs(normal.X) < 0.8f ? Vector3.UnitX : Vector3.UnitY));
        var up = Vector3.Cross(normal, side);
        var sum = 0f;

        for (var i = 0; i < Rays; i++)
        {
            var radius = MathF.Sqrt((i + 0.5f) / Rays);
            var angle = i * GoldenAngle;
            var way = side * (radius * MathF.Cos(angle))
                + up * (radius * MathF.Sin(angle))
                + normal * MathF.Sqrt(1 - radius * radius);
            sum += _tree.Cast(point + normal * Above, way, Far) / Far;
        }

        return sum / Rays;
    }
}
