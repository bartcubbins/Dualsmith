// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Dualsmith.Pad3D;
using SkiaSharp;

namespace Dualsmith.Controls.Pad3D;

/// <summary>
/// Static pictures of the controller: a large one with a shadow, and a small square one for desktop notifications.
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
        using var whole = ToImage(_whole);
        using var free = ToImage(_free);
        using var square = Square(free);
        SavePng(square, notice);
        SavePng(whole, picture);
    }

    private static SKImage ToImage(byte[] pixels) => SKImage.FromPixelCopy(
        new SKImageInfo(Width, Height, SKColorType.Rgba8888, SKAlphaType.Premul), pixels);

    // Written to a temporary file first, so that nobody reads an incomplete file.
    private static void SavePng(SKImage image, string file)
    {
        var part = file + ".part";
        using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
        using (var saved = File.Create(part))
        {
            data.SaveTo(saved);
        }

        File.Move(part, file, true);
    }

    // Crops the picture to a square around the controller.
    private SKImage Square(SKImage all)
    {
        const int side = PadPicture.NoticeSide;
        var box = GetBounds(_free);
        var high = side * box.Height / box.Width;
        using var surface = SKSurface.Create(new SKImageInfo(side, side, SKColorType.Rgba8888, SKAlphaType.Premul));
        surface.Canvas.DrawImage(
            all,
            box,
            SKRect.Create(0, (side - high) / 2, side, high),
            new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));

        return surface.Snapshot();
    }

    private static SKRect GetBounds(byte[] pixels)
    {
        // Alpha threshold for the controller.
        const int seen = 20;
        var (left, top, right, bottom) = (Width, Height, 0, 0);
        var all = MemoryMarshal.Cast<byte, uint>(pixels);

        for (var i = 0; i < all.Length; i++)
        {
            if (all[i] >> 24 <= seen) continue;

            var (x, y) = (i % Width, i / Width);
            (left, right) = (Math.Min(left, x), Math.Max(right, x + 1));
            (top, bottom) = (Math.Min(top, y), Math.Max(bottom, y + 1));
        }

        return new SKRect(left, top, right, bottom);
    }
}
