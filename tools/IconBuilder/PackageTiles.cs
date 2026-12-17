// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Drawing;
using System.Drawing.Imaging;

/// <summary>The images referenced by Package.appxmanifest, for each display scale.</summary>
static class PackageTiles
{
    // The size of a tile at 100 %, and the size of the icon in its centre.
    private static readonly (string Name, int Width, int Height, int Icon)[] Tiles =
    [
        ("StoreLogo", 50, 50, 50),
        ("Square44x44Logo", 44, 44, 44),
        ("Square71x71Logo", 71, 71, 48),
        ("Square150x150Logo", 150, 150, 100),
        ("Square310x310Logo", 310, 310, 200),
        ("Wide310x150Logo", 310, 150, 100),
    ];

    public static void Create(string folder)
    {
        foreach (var (name, width, height, icon) in Tiles)
        {
            foreach (var scale in new[] { 100, 125, 150, 200, 400 })
            {
                int Scaled(int length) => (int)MathF.Round(length * scale / 100f, MidpointRounding.AwayFromZero);

                Pictures.Save(Tile(Scaled(width), Scaled(height), Scaled(icon)), folder, $"{name}.scale-{scale}.png");
            }
        }

        // Used by the taskbar and lists. "Unplated" has no background in the accent colour.
        foreach (var size in new[] { 16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256 })
        {
            foreach (var form in new[] { "", "_altform-unplated", "_altform-lightunplated" })
            {
                Pictures.Save(Tile(size, size, size), folder, $"Square44x44Logo.targetsize-{size}{form}.png");
            }
        }
    }

    private static Bitmap Tile(int width, int height, int size)
    {
        var picture = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using var icon = AppIcon.Sharp(size);
        using var g = Graphics.FromImage(picture);
        g.DrawImage(icon, (width - size) / 2, (height - size) / 2, size, size);

        return picture;
    }
}
