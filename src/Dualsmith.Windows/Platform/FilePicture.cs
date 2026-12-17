// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Windows.Storage;
using Windows.Storage.FileProperties;

namespace Dualsmith.Platform;

/// <summary>File thumbnails as shown in Explorer: the icon of a program or a scaled-down picture.</summary>
internal static class FilePicture
{
    private const uint Pixels = 128;

    /// <returns>False if the file has no picture.</returns>
    public static async Task<bool> Save(string path, string picture)
    {
        var file = await StorageFile.GetFileFromPathAsync(path);
        using var icon = await file.GetThumbnailAsync(
            ThumbnailMode.SingleItem, Pixels, ThumbnailOptions.ResizeThumbnail);
        if (icon == null) return false;

        await using var saved = File.Create(picture);
        await icon.AsStreamForRead().CopyToAsync(saved);
        return true;
    }
}
