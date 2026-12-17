// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.Effects;

/// <summary>
/// Downscales a screen capture on the CPU. Samples a few points per cell, which is accurate enough for a colour and
/// does not slow down games.
/// </summary>
public sealed class TinyPicture
{
    // Sample points per row and column of each cell.
    private const int MaxWidth = 48, Points = 8;
    private const int PixelBytes = 4;

    public int Width { get; }
    public int Height { get; }

    /// <summary>BGRX, tightly packed.</summary>
    public byte[] Bgra { get; }

    public int Stride => Width * PixelBytes;

    /// <param name="pixels">4 bytes per pixel.</param>
    /// <param name="stride">Row pitch in bytes.</param>
    /// <param name="isRedFirst">RGBA instead of BGRA.</param>
    public TinyPicture(ReadOnlySpan<byte> pixels, int width, int height, int stride, bool isRedFirst)
    {
        Width = Math.Min(width, MaxWidth);
        Height = Math.Clamp(height * Width / width, 1, height);
        Bgra = new byte[Stride * Height];
        var (blue, red) = isRedFirst ? (2, 0) : (0, 2);

        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                int r = 0, g = 0, b = 0;
                for (var i = 0; i < Points * Points; i++)
                {
                    // Centre of each cell.
                    var column = (2 * (x * Points + i % Points) + 1) * width / (2 * Width * Points);
                    var row = (2 * (y * Points + i / Points) + 1) * height / (2 * Height * Points);
                    var pixel = pixels.Slice(row * stride + column * PixelBytes, PixelBytes);
                    b += pixel[blue];
                    g += pixel[1];
                    r += pixel[red];
                }

                var at = y * Stride + x * PixelBytes;
                const int all = Points * Points;
                (Bgra[at], Bgra[at + 1], Bgra[at + 2]) = ((byte)(b / all), (byte)(g / all), (byte)(r / all));
            }
        }
    }
}
