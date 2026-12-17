// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using SkiaSharp;

namespace Dualsmith.Platform;

/// <summary>Creates a scaled-down picture. Linux executables contain no icon.</summary>
internal static class FilePicture
{
    private const int Pixels = 128;

    /// <returns>False if the file is not a picture.</returns>
    public static Task<bool> Save(string path, string picture) => Task.Run(() =>
    {
        using var whole = SKBitmap.Decode(path);
        if (whole == null) return false;

        var part = (float)Pixels / Math.Max(whole.Width, whole.Height);
        var size = new SKImageInfo(
            Math.Max(1, (int)(whole.Width * part)), Math.Max(1, (int)(whole.Height * part)));
        using var small = whole.Resize(size, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        using var saved = File.Create(picture);

        return small.Encode(saved, SKEncodedImageFormat.Png, 100);
    });
}
