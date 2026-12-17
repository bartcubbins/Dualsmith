// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Dualsmith.Pad3D;

namespace Dualsmith.Controls.Pad3D;

/// <summary>
/// Static pictures of the controller: a large one with a shadow, and a small square one for notifications. Shared by
/// the app and tools/PadPictures.
/// </summary>
public sealed class StillPicture
{
    private const int Width = PadPicture.Width, Height = PadPicture.Height;

    private readonly byte[] _whole, _free;

    /// <summary>Must be created on the renderer thread. Can be saved on any thread.</summary>
    public StillPicture(PadRenderer renderer, PadSkin skin)
    {
        var pose = PadPicture.Pose(skin);
        _whole = renderer.Read(pose, Width, Height);
        _free = renderer.Read(pose, Width, Height, false);
    }

    public void Save(string picture, string notice)
    {
        using var whole = ToBitmap(_whole, Width, Height);
        using var free = ToBitmap(_free, Width, Height);
        using var square = Square(free);
        SavePng(square, notice);
        SavePng(whole, picture);
    }

    // Written to a temporary file first, so that nobody reads an incomplete file.
    private static void SavePng(Bitmap bitmap, string file)
    {
        var part = file + ".part";
        bitmap.Save(part, ImageFormat.Png);
        File.Move(part, file, true);
    }

    public static Bitmap ToBitmap(byte[] pixels, int width, int height)
    {
        var picture = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        var bits = picture.LockBits(
            new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);

        for (var y = 0; y < height; y++)
        {
            Marshal.Copy(pixels, y * width * 4, bits.Scan0 + y * bits.Stride, width * 4);
        }

        picture.UnlockBits(bits);
        return picture;
    }

    // The notification centre crops pictures that are not square.
    private static Bitmap Square(Bitmap all)
    {
        const int side = PadPicture.NoticeSide;
        var box = GetBounds(all);
        var picture = new Bitmap(side, side, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(picture);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var high = side * box.Height / box.Width;
        g.DrawImage(all, new Rectangle(0, (side - high) / 2, side, high), box, GraphicsUnit.Pixel);

        return picture;
    }

    /// <summary>Crops the transparent border.</summary>
    public static Rectangle GetBounds(Bitmap all)
    {
        var box = Rectangle.Empty;
        for (var y = 0; y < all.Height; y += 2)
        {
            for (var x = 0; x < all.Width; x += 2)
            {
                if (all.GetPixel(x, y).A <= 20) continue;

                var one = new Rectangle(x, y, 1, 1);
                box = box.IsEmpty ? one : Rectangle.Union(box, one);
            }
        }

        return box;
    }
}
