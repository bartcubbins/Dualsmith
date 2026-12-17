// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Drawing;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

/// <summary>
/// Reads textures and compresses them to BC1, BC4 and BC5 with all mip levels. All textures are square.
/// </summary>
public static class Textures
{
    /// <summary>RGB values 0..255, halved until the texture fits.</summary>
    public static Vector3[] Read(string path, int size)
    {
        using var file = new Bitmap(path);
        var width = file.Width;
        var data = file.LockBits(
            new Rectangle(0, 0, width, width), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        var bytes = new byte[data.Stride * width];
        Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
        file.UnlockBits(data);

        var pixels = new Vector3[width * width];
        for (var y = 0; y < width; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = y * data.Stride + 3 * x;
                // BGR
                pixels[y * width + x] = new Vector3(bytes[i + 2], bytes[i + 1], bytes[i]);
            }
        }

        for (; width > size; width /= 2)
        {
            pixels = Half(pixels, width);
        }

        return pixels;
    }

    // Averages 2 x 2 pixels.
    private static Vector3[] Half(Vector3[] pixels, int width)
    {
        var half = width / 2;
        var result = new Vector3[half * half];
        Parallel.For(0, half, y =>
        {
            for (var x = 0; x < half; x++)
            {
                var i = 2 * y * width + 2 * x;
                result[y * half + x] = (pixels[i] + pixels[i + 1] + pixels[i + width] + pixels[i + width + 1]) / 4;
            }
        });

        return result;
    }

    /// <summary>Compresses all mip levels down to 4 x 4 pixels.</summary>
    /// <param name="encode">Encodes a block of 4 x 4 pixels.</param>
    public static byte[] Pack(Vector3[] pixels, int width, int blockSize, Action<Vector3[], Span<byte>> encode)
    {
        var result = new List<byte>();
        for (; width >= 4; width /= 2)
        {
            result.AddRange(PackLevel(pixels, width, blockSize, encode));
            pixels = Half(pixels, width);
        }

        return [.. result];
    }

    private static byte[] PackLevel(Vector3[] pixels, int width, int blockSize, Action<Vector3[], Span<byte>> encode)
    {
        // In a row.
        var blocks = width / 4;
        var level = new byte[blocks * blocks * blockSize];
        Parallel.For(0, blocks, row =>
        {
            var block = new Vector3[16];
            for (var column = 0; column < blocks; column++)
            {
                for (var i = 0; i < 16; i++)
                {
                    block[i] = pixels[(row * 4 + i / 4) * width + column * 4 + i % 4];
                }

                encode(block, level.AsSpan((row * blocks + column) * blockSize, blockSize));
            }
        });

        return level;
    }

    /// <summary>Red and green channels, for normals.</summary>
    public static void Bc5(Vector3[] block, Span<byte> target)
    {
        PackChannel(block, 0, target[..8]);
        PackChannel(block, 1, target[8..]);
    }

    /// <summary>Red channel only.</summary>
    public static void Bc4(Vector3[] block, Span<byte> target) => PackChannel(block, 0, target);

    // The maximum and minimum, then a 3-bit interpolation index per pixel.
    private static void PackChannel(Vector3[] block, int channel, Span<byte> target)
    {
        var max = (int)MathF.Round(block.Max(v => v[channel]));
        var min = (int)MathF.Round(block.Min(v => v[channel]));
        target[0] = (byte)max;
        target[1] = (byte)min;
        if (max == min) return;

        ulong bits = 0;
        for (var i = 0; i < 16; i++)
        {
            var step = (int)MathF.Round((max - block[i][channel]) / (max - min) * 7);
            // The format stores both endpoints first, followed by the interpolated values.
            var code = Math.Clamp(step, 0, 7) switch { 0 => 0, 7 => 1, var between => between + 1 };
            bits |= (ulong)code << (3 * i);
        }

        for (var i = 0; i < 6; i++)
        {
            target[2 + i] = (byte)(bits >> (8 * i));
        }
    }

    /// <summary>
    /// Two colours per block and a 2-bit index per pixel that selects one of them or a blend of both.
    /// </summary>
    public static void Bc1(Vector3[] block, Span<byte> target)
    {
        // Endpoints of the diagonal along which the colours are distributed.
        var mean = block.Aggregate(Vector3.Zero, (sum, v) => sum + v) / 16;
        var axis = block.MaxBy(v => (v - mean).LengthSquared()) - mean;
        var first = To565(block.MaxBy(v => Vector3.Dot(v, axis)));
        var second = To565(block.MinBy(v => Vector3.Dot(v, axis)));

        // The order of the endpoints selects the block mode.
        if (first < second)
        {
            (first, second) = (second, first);
        }

        BitConverter.TryWriteBytes(target, (ushort)first);
        BitConverter.TryWriteBytes(target[2..], (ushort)second);
        if (first == second) return;

        var a = From565(first);
        var b = From565(second);
        Vector3[] palette = [a, b, (2 * a + b) / 3, (a + 2 * b) / 3];
        uint bits = 0;

        for (var i = 0; i < 16; i++)
        {
            var color = block[i];
            var nearest = Enumerable.Range(0, 4).MinBy(k => (palette[k] - color).LengthSquared());
            bits |= (uint)nearest << (2 * i);
        }

        BitConverter.TryWriteBytes(target[4..], bits);
    }

    // Converts to RGB565.
    private static int To565(Vector3 color)
    {
        var red = (int)MathF.Round(color.X / 255 * 31);
        var green = (int)MathF.Round(color.Y / 255 * 63);
        var blue = (int)MathF.Round(color.Z / 255 * 31);

        return red << 11 | green << 5 | blue;
    }

    private static Vector3 From565(int color) =>
        new((color >> 11) * 255 / 31f, (color >> 5 & 63) * 255 / 63f, (color & 31) * 255 / 31f);
}
