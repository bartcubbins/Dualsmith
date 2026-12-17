// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

/// <summary>The icon for designers and press.</summary>
static class DesignFiles
{
    public static void Create(string folder)
    {
        var layers = AppIcon.Tile(false);
        var bare = layers.Skip(1).ToList();
        File.WriteAllText(Path.Combine(folder, "icon.svg"), Svg.Write(layers));
        File.WriteAllText(Path.Combine(folder, "icon-no-background.svg"), Svg.Write(bare));
        Pictures.Save(AppIcon.Picture(layers, 1024), folder, "icon-1024.png");
        Pictures.Save(AppIcon.Picture(layers, 4096), folder, "icon-4096.png");
        Pictures.Save(AppIcon.Picture(bare, 4096), folder, "icon-no-background-4096.png");

        const int size = 2048;
        using var whole = AppIcon.Picture(layers, size);
        var parts = layers.Select(l => (l.Name, AppIcon.Picture([l], size))).ToList();
        Psd.Write(Path.Combine(folder, "icon.psd"), parts, whole);
    }
}
