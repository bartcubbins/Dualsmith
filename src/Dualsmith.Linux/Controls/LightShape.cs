// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Pad3D;
using SkiaSharp;

namespace Dualsmith.Controls;

/// <summary>Light intensity around one slot of the lightbar. Same formula as Beam in Pad.hlsl.</summary>
internal static class LightShape
{
    // Dithering against banding.
    private const float Grain = 1.5f;

    // The range of the glow in centimetres: sideways and up, and down.
    private const float Far = 23, FarDown = 13;

    /// <summary>In logical pixels, with the light slot at 0.</summary>
    /// <param name="width">Size of the view with the controller, like <paramref name="height"/>.</param>
    /// <param name="distance">See <see cref="PadPose.Distance"/>.</param>
    public static SKRect GetSize(float width, float height, float distance)
    {
        // In centimetres on the wall behind the controller, like in the shader.
        var half = new PadPose { Distance = distance }.WallSize(width / height);
        var (x, y) = (width / (2 * half.X), height / (2 * half.Y));
        return SKRect.Create(-Far * x, -Far * y, 2 * Far * x, (Far + FarDown) * y);
    }

    /// <summary>Draws an alpha mask. The colour is applied later.</summary>
    /// <param name="scale">DPI scale of the monitor.</param>
    public static SKImage Draw(SKRect size, float scale)
    {
        var width = (int)MathF.Ceiling(size.Width * scale);
        var height = (int)MathF.Ceiling(size.Height * scale);

        // The light is separable into rows and columns.
        var (near, wide, far) = (new float[width], new float[width], new float[width]);
        for (var i = 0; i < width; i++)
        {
            var x = Far * (2f * i / width - 1);
            near[i] = 0.20f * Soft(x / 3.2f);
            wide[i] = 0.13f * Soft(x / 6.3f);
            far[i] = 0.05f * Soft(x / 12.5f);
        }

        var strengths = new byte[width * height];
        var random = new Random(1);

        for (var j = 0; j < height; j++)
        {
            var y = Far - (Far + FarDown) * j / height;
            var (nearRow, wideRow) = (Soft(y / 3.2f) * 255, Soft(y / 6.3f) * 255);
            // Extends further up than down.
            var farRow = Soft(y / (y > 0 ? 12.5f : 5.8f)) * 255;

            for (var i = 0; i < width; i++)
            {
                var strength = near[i] * nearRow + wide[i] * wideRow + far[i] * farRow;
                var grain = (random.NextSingle() - 0.5f) * Grain * Math.Min(strength / 4, 1);
                strengths[j * width + i] = (byte)Math.Clamp(strength + grain + 0.5f, 0, 255);
            }
        }

        return SKImage.FromPixelCopy(new SKImageInfo(width, height, SKColorType.Alpha8, SKAlphaType.Premul), strengths);
    }

    private static float Soft(float x) => MathF.Exp(-x * x);
}
