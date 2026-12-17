// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using SkiaSharp;

namespace Dualsmith.Controls;

/// <summary>
/// Approximates Mica from a wallpaper: strongly blurred, normalised to the brightness of the theme and tinted with the
/// theme colour.
/// </summary>
internal static class MicaPicture
{
    private const int Width = 480, Small = 64;
    // In pixels of the picture at 1/16 scale.
    private const float Blur = 4;

    /// <returns>Null if the file cannot be read as a picture.</returns>
    public static SKImage? Create(string file, bool isDark)
    {
        try
        {
            using var whole = SKBitmap.Decode(file);
            if (whole == null) return null;

            using var picture = whole.Resize(
                new SKImageInfo(Width, Math.Max(1, Width * whole.Height / whole.Width), SKColorType.Rgba8888),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            var (pixels, width, height) = Shrink(picture);
            // Each pass transposes the picture.
            pixels = Blurred(Blurred(pixels, width, height), height, width);

            return Enlarge(pixels, width, height, isDark);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static (Vector3[] Pixels, int Width, int Height) Shrink(SKBitmap picture)
    {
        var (width, height) = (picture.Width, picture.Height);
        var row = picture.RowBytes;
        var bytes = picture.GetPixelSpan();
        var smallHeight = Math.Max(1, Small * height / width);
        var small = new Vector3[Small * smallHeight];
        var counts = new int[small.Length];

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var to = y * smallHeight / height * Small + x * Small / width;
                var from = y * row + x * 4;
                small[to] += new Vector3(bytes[from], bytes[from + 1], bytes[from + 2]) / 255;
                counts[to]++;
            }
        }

        for (var i = 0; i < small.Length; i++)
        {
            small[i] /= Math.Max(1, counts[i]);
        }

        return (small, Small, smallHeight);
    }

    // Blurs the rows and returns the transposed picture, so that two passes blur both directions.
    private static Vector3[] Blurred(Vector3[] pixels, int width, int height)
    {
        const int reach = (int)(Blur * 3);
        var weights = Enumerable.Range(-reach, 2 * reach + 1)
            .Select(i => MathF.Exp(-i * i / (2 * Blur * Blur)))
            .ToArray();
        var all = weights.Sum();
        var turned = new Vector3[pixels.Length];

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var sum = Vector3.Zero;
                for (var i = -reach; i <= reach; i++)
                {
                    sum += pixels[y * width + Math.Clamp(x + i, 0, width - 1)] * weights[i + reach];
                }

                turned[x * height + y] = sum / all;
            }
        }

        return turned;
    }

    private static SKImage Enlarge(Vector3[] pixels, int width, int height, bool isDark)
    {
        var size = new SKImageInfo(Width, Width * height / width, SKColorType.Rgba8888, SKAlphaType.Opaque);
        var large = new byte[size.BytesSize];

        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                var color = At((x + 0.5f) * width / size.Width - 0.5f, (y + 0.5f) * height / size.Height - 0.5f);
                var c = MicaColor.Tint(color, isDark);
                var to = y * size.RowBytes + x * 4;
                (large[to], large[to + 1], large[to + 2], large[to + 3]) = (Part(c.X), Part(c.Y), Part(c.Z), 255);
            }
        }

        return SKImage.FromPixelCopy(size, large);

        static byte Part(float v) => (byte)Math.Clamp(MathF.Round(v * 255), 0, 255);

        Vector3 At(float x, float y)
        {
            x = Math.Clamp(x, 0, width - 1);
            y = Math.Clamp(y, 0, height - 1);
            int left = (int)x, right = Math.Min(left + 1, width - 1);
            int top = (int)y, under = Math.Min(top + 1, height - 1);

            return Vector3.Lerp(
                Vector3.Lerp(pixels[top * width + left], pixels[top * width + right], x - left),
                Vector3.Lerp(pixels[under * width + left], pixels[under * width + right], x - left),
                y - top);
        }
    }
}
