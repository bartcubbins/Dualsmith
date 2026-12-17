// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Drawing;
using System.Drawing.Imaging;
using Dualsmith.Controls.Pad3D;
using Dualsmith.Pad3D;

/// <summary>The blurred outline of the controller, shown behind its static picture.</summary>
static class PadShadow
{
    // A third of the picture is enough for something blurred.
    private const int Width = 350, Height = 233, Radius = 3, Passes = 3;
    private const float Strength = 0.45f;

    public static void Save(PadRenderer renderer, string file)
    {
        using var pad = StillPicture.ToBitmap(
            renderer.Read(PadPicture.Pose(PadSkin.All[0]), Width, Height, false), Width, Height);
        var alpha = new float[Width, Height];
        for (var x = 0; x < Width; x++)
        {
            for (var y = 0; y < Height; y++)
            {
                alpha[x, y] = pad.GetPixel(x, y).A;
            }
        }

        // Several box blurs are close to a Gaussian one.
        for (var i = 0; i < Passes; i++)
        {
            alpha = Blur(alpha);
        }

        using var shadow = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
        for (var x = 0; x < Width; x++)
        {
            for (var y = 0; y < Height; y++)
            {
                shadow.SetPixel(x, y, Color.FromArgb((int)(alpha[x, y] * Strength), 0, 0, 0));
            }
        }

        shadow.Save(file, ImageFormat.Png);
    }

    private static float[,] Blur(float[,] from)
    {
        var to = new float[Width, Height];
        for (var x = Radius; x < Width - Radius; x++)
        {
            for (var y = Radius; y < Height - Radius; y++)
            {
                var sum = 0f;
                for (var dx = -Radius; dx <= Radius; dx++)
                {
                    for (var dy = -Radius; dy <= Radius; dy++)
                    {
                        sum += from[x + dx, y + dy];
                    }
                }

                to[x, y] = sum / ((2 * Radius + 1) * (2 * Radius + 1));
            }
        }

        return to;
    }
}
