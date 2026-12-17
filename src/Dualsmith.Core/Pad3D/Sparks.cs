// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;

namespace Dualsmith.Pad3D;

/// <summary>
/// Sparks and the flash of a <see cref="Blow"/>. Each one consists of six vertices positioned by the shader. Must match
/// Sparks.vert and SparksVS in Pad.hlsl.
/// </summary>
public static class Sparks
{
    // Until the last one is gone.
    private const float Seconds = 1.4f;

    /// <summary>Shader constants of one blow.</summary>
    /// <param name="About">Time since the blow, picture size and <see cref="GetScale"/>.</param>
    /// <param name="Hit">Position in pixels, seed of the random numbers, 1 = in all directions.</param>
    /// <param name="Points">Number of vertices.</param>
    public readonly record struct Burst(Vector4 About, Vector4 Hit, int Points);

    /// <summary>All blows whose sparks are still flying.</summary>
    public static IEnumerable<Burst> Get(PadPose pose, int width, int height)
    {
        if (pose.Trick is not { } trick) yield break;

        var size = new Vector2(width, height);
        for (var i = 0; i < trick.Blows.Count; i++)
        {
            var blow = trick.Blows[i];
            var t = trick.Time - blow.At;
            if (t is < 0 or > Seconds) continue;

            // The first one is the flash.
            yield return new Burst(
                new Vector4(t, width, height, GetScale(pose, size)),
                new Vector4(pose.InPicture(blow.Place, size), i * 1000, blow.IsRound ? 1 : 0),
                (blow.Count + 1) * 6);
        }
    }

    /// <summary>White on a dark page, blue on a light one.</summary>
    public static Vector4 GetColor(bool isDark) => new(PadSkin.Rgb(isDark ? 0xDCECFF : 0x2F66B8), 1);

    /// <summary>
    /// Pixels per unit of length in the shaders of the sparks and the hammer, so that they fit the controller at any
    /// size.
    /// </summary>
    internal static float GetScale(PadPose pose, Vector2 size) => 14.6f * pose.PointsPerCm(size);
}
