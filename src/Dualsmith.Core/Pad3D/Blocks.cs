// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Pad3D;

/// <summary>
/// Decodes block-compressed textures for devices without hardware support: phones and some Linux drivers.
/// </summary>
internal static class Blocks
{
    /// <summary>Decodes BC1 without transparency to RGBA, 8 bytes per 4 x 4 block.</summary>
    public static byte[] Color(ReadOnlySpan<byte> data, int size)
    {
        var pixels = new byte[size * size * 4];
        Span<byte> palette = stackalloc byte[16];

        for (int block = 0, at = 0; at < data.Length; block++, at += 8)
        {
            int a = data[at] | data[at + 1] << 8, b = data[at + 2] | data[at + 3] << 8;
            Unpack(a, palette);
            Unpack(b, palette[4..]);

            for (var c = 0; c < 3; c++)
            {
                int x = palette[c], y = palette[4 + c];
                palette[8 + c] = (byte)(a > b ? (2 * x + y + 1) / 3 : (x + y) / 2);
                palette[12 + c] = (byte)(a > b ? (x + 2 * y + 1) / 3 : 0);
            }

            palette[11] = palette[15] = 255;
            var bits = BitConverter.ToUInt32(data.Slice(at + 4, 4));
            var corner = Corner(block, size);

            for (var i = 0; i < 16; i++, bits >>= 2)
            {
                palette.Slice((int)(bits & 3) * 4, 4).CopyTo(pixels.AsSpan((corner + (i >> 2) * size + (i & 3)) * 4));
            }
        }

        return pixels;
    }

    /// <summary>Decodes BC4 (one channel) or BC5 (two), 8 bytes per channel and block.</summary>
    public static byte[] Channels(ReadOnlySpan<byte> data, int size, int channels)
    {
        var pixels = new byte[size * size * channels];
        Span<byte> palette = stackalloc byte[8];

        for (int n = 0, at = 0; at < data.Length; n++, at += 8)
        {
            var block = n / channels;
            var channel = n % channels;
            int a = data[at], b = data[at + 1];
            palette[0] = (byte)a;
            palette[1] = (byte)b;

            var steps = a > b ? 7 : 5;
            for (var i = 1; i < steps; i++)
            {
                palette[i + 1] = (byte)(((steps - i) * a + i * b + steps / 2) / steps);
            }

            if (steps == 5)
            {
                palette[6] = 0;
                palette[7] = 255;
            }

            ulong bits = 0;
            for (var i = 0; i < 6; i++)
            {
                bits |= (ulong)data[at + 2 + i] << 8 * i;
            }

            var corner = Corner(block, size);
            for (var i = 0; i < 16; i++, bits >>= 3)
            {
                pixels[(corner + (i >> 2) * size + (i & 3)) * channels + channel] = palette[(int)(bits & 7)];
            }
        }

        return pixels;
    }

    private static int Corner(int block, int size) => block / (size / 4) * 4 * size + block % (size / 4) * 4;

    private static void Unpack(int c, Span<byte> rgba)
    {
        int r = c >> 11, g = c >> 5 & 63, b = c & 31;
        rgba[0] = (byte)(r << 3 | r >> 2);
        rgba[1] = (byte)(g << 2 | g >> 4);
        rgba[2] = (byte)(b << 3 | b >> 2);
        rgba[3] = 255;
    }
}
