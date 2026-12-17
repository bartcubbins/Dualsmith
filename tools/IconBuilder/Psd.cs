// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

/// <summary>
/// Writes layered PSD files for Photoshop, Affinity, GIMP and Krita. RGBA with 8 bits per channel and RLE compression.
/// Format: https://www.adobe.com/devnet-apps/photoshop/fileformatashtml/
/// </summary>
static class Psd
{
    // PackBits compression.
    private const int Packed = 1;

    // The byte order of a pixel.
    private const int Blue = 0, Green = 1, Red = 2, Alpha = 3;

    /// <param name="layers">Layers of equal size, back to front, with ASCII names.</param>
    /// <param name="all">The merged picture, for programs without layer support.</param>
    public static void Write(string file, IReadOnlyList<(string Name, Bitmap Picture)> layers, Bitmap all)
    {
        using var target = File.Create(file);
        WriteHead(target, all.Width, all.Height);
        WriteLayers(target, layers);
        WriteWhole(target, all);
    }

    private static void WriteHead(Stream file, int width, int height)
    {
        file.Write("8BPS"u8);
        Short(file, 1); // version
        file.Write(new byte[6]);
        Short(file, 4); // channels
        Int(file, height);
        Int(file, width);
        Short(file, 8); // bits
        Short(file, 3); // RGB
        Int(file, 0);   // no palette
        Int(file, 0);   // no resources
    }

    // The records of all layers, followed by their pixels.
    private static void WriteLayers(Stream file, IReadOnlyList<(string Name, Bitmap Picture)> layers)
    {
        var info = new MemoryStream();
        var pixels = new MemoryStream();
        // Negative: the first alpha channel contains the transparency of the merged image.
        Short(info, -layers.Count);

        foreach (var (name, picture) in layers)
        {
            WriteLayer(info, pixels, name, picture);
        }

        pixels.WriteTo(info);
        if (info.Length % 2 != 0)
        {
            info.WriteByte(0);
        }

        Int(file, (int)info.Length + 8);
        Int(file, (int)info.Length);
        info.WriteTo(file);
        // No global mask.
        Int(file, 0);
    }

    private static void WriteLayer(Stream info, Stream pixels, string name, Bitmap picture)
    {
        var data = Pixels(picture);
        var box = Used(data, picture.Width);
        foreach (var edge in new[] { box.Top, box.Left, box.Bottom, box.Right })
        {
            Int(info, edge);
        }

        // Channels.
        Short(info, 4);
        foreach (var (id, color) in new[] { (-1, Alpha), (0, Red), (1, Green), (2, Blue) })
        {
            var (counts, packed) = Pack(data, picture.Width, box, color);
            Short(info, id);
            Int(info, 2 + counts.Length + packed.Length);
            Short(pixels, Packed);
            pixels.Write(counts);
            pixels.Write(packed);
        }

        // Normal blend mode.
        info.Write("8BIMnorm"u8);
        // Opaque, visible.
        info.Write([255, 0, 0, 0]);

        var title = Encoding.ASCII.GetBytes(name);
        // Includes the length byte, padded to a multiple of four.
        var padded = (title.Length + 1 + 3) / 4 * 4;
        Int(info, 8 + padded);
        // No mask.
        Int(info, 0);
        // No blending ranges.
        Int(info, 0);
        info.WriteByte((byte)title.Length);
        info.Write(title);
        info.Write(new byte[padded - 1 - title.Length]);
    }

    private static void WriteWhole(Stream file, Bitmap all)
    {
        var data = Pixels(all);
        var box = new Rectangle(0, 0, all.Width, all.Height);
        var channels = new[] { Red, Green, Blue, Alpha }.Select(c => Pack(data, all.Width, box, c)).ToList();
        Short(file, Packed);

        foreach (var channel in channels)
        {
            file.Write(channel.Counts);
        }

        foreach (var channel in channels)
        {
            file.Write(channel.Packed);
        }
    }

    private static byte[] Pixels(Bitmap picture)
    {
        var bits = picture.LockBits(
            new Rectangle(0, 0, picture.Width, picture.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var data = new byte[picture.Width * picture.Height * 4];
        Marshal.Copy(bits.Scan0, data, 0, data.Length);
        picture.UnlockBits(bits);

        return data;
    }

    // The bounding box of all visible pixels.
    private static Rectangle Used(byte[] data, int width)
    {
        int left = int.MaxValue, top = int.MaxValue, right = 0, bottom = 0;
        for (var i = Alpha; i < data.Length; i += 4)
        {
            if (data[i] == 0) continue;

            var x = i / 4 % width;
            var y = i / 4 / width;
            left = Math.Min(left, x);
            top = Math.Min(top, y);
            right = Math.Max(right, x + 1);
            bottom = Math.Max(bottom, y + 1);
        }

        return right == 0 ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right, bottom);
    }

    // PackBits run-length encoding. Returns the compressed length of each row, and the data.
    private static (byte[] Counts, byte[] Packed) Pack(byte[] data, int width, Rectangle box, int color)
    {
        var counts = new MemoryStream();
        var packed = new MemoryStream();
        var row = new byte[box.Width];

        for (var y = box.Top; y < box.Bottom; y++)
        {
            for (var x = 0; x < row.Length; x++)
            {
                row[x] = data[(y * width + box.Left + x) * 4 + color];
            }

            var start = packed.Length;
            PackRow(row, packed);
            Short(counts, (int)(packed.Length - start));
        }

        return (counts.ToArray(), packed.ToArray());
    }

    private static void PackRow(byte[] row, Stream packed)
    {
        // Maximum run length, and the minimum that saves space.
        const int max = 128, worth = 3;

        for (var i = 0; i < row.Length;)
        {
            var same = Same(i);
            if (same >= worth)
            {
                packed.WriteByte((byte)(1 - same));
                packed.WriteByte(row[i]);
                i += same;
                continue;
            }

            var end = i;
            while (end < row.Length && end - i < max && Same(end) < worth)
            {
                end++;
            }

            packed.WriteByte((byte)(end - i - 1));
            packed.Write(row, i, end - i);
            i = end;
        }

        // Length of the run of equal bytes.
        int Same(int from)
        {
            var count = 1;
            while (count < max && from + count < row.Length && row[from + count] == row[from])
            {
                count++;
            }

            return count;
        }
    }

    private static void Short(Stream stream, int value)
    {
        Span<byte> bytes = stackalloc byte[2];
        BinaryPrimitives.WriteInt16BigEndian(bytes, unchecked((short)value));
        stream.Write(bytes);
    }

    private static void Int(Stream stream, int value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        stream.Write(bytes);
    }
}
