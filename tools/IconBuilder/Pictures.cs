// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Drawing;
using System.Drawing.Imaging;

static class Pictures
{
    /// <summary>Supersampling factor for small pictures.</summary>
    public const int Over = 8;

    /// <summary>Averages <see cref="Over"/> x <see cref="Over"/> pixels.</summary>
    public static Bitmap Shrink(Bitmap big, int size)
    {
        var result = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                result.SetPixel(x, y, Average(big, x * Over, y * Over));
            }
        }

        return result;
    }

    // Weighted by alpha, otherwise transparent pixels would darken the edges.
    private static Color Average(Bitmap big, int left, int top)
    {
        const int count = Over * Over;
        float alpha = 0, red = 0, green = 0, blue = 0;

        for (var i = 0; i < count; i++)
        {
            var p = big.GetPixel(left + i % Over, top + i / Over);
            alpha += p.A;
            red += p.R * p.A;
            green += p.G * p.A;
            blue += p.B * p.A;
        }

        if (alpha == 0) return Color.Empty;

        static int Round(float v) => (int)MathF.Round(v);

        return Color.FromArgb(Round(alpha / count), Round(red / alpha), Round(green / alpha), Round(blue / alpha));
    }

    public static byte[] ToPng(Bitmap picture)
    {
        using var memory = new MemoryStream();
        picture.Save(memory, ImageFormat.Png);
        return memory.ToArray();
    }

    /// <summary>Saves and disposes the picture.</summary>
    public static void Save(Bitmap picture, string folder, string name)
    {
        Directory.CreateDirectory(folder);
        picture.Save(Path.Combine(folder, name), ImageFormat.Png);
        picture.Dispose();
    }
}
