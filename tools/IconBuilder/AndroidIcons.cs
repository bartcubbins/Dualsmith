// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Drawing;

/// <summary>The Android launcher icon and the two monochrome icons.</summary>
static class AndroidIcons
{
    public static void Create(string resources)
    {
        foreach (var (folder, size) in new[] { ("mipmap-xhdpi", 216), ("mipmap-xxhdpi", 324), ("mipmap-xxxhdpi", 432) })
        {
            Pictures.Save(Foreground(size), Path.Combine(resources, folder), "icon_foreground.png");
        }

        SaveVector(resources, "icon_monochrome", 108, 60);
        SaveVector(resources, "ic_pad", 24, 21);
    }

    // Without the background: Android applies its own mask and may crop a third of the picture. The background colour
    // is icon_background in styles.xml.
    private static Bitmap Foreground(int size)
    {
        var middle = new PointF(AppIcon.Canvas / 2, AppIcon.Canvas / 2);
        var marks = Color.FromArgb(236, 238, 242);
        return AppIcon.Picture(AppIcon.Controller(AppIcon.Canvas * 62 / 108, middle, false, marks), size);
    }

    private static void SaveVector(string resources, string name, int size, float width)
    {
        using var path = AppIcon.Silhouette(width, new PointF(size / 2f, size / 2f));
        var attributes = $"""android:width="{size}dp" android:height="{size}dp" """
            + $"""android:viewportWidth="{size}" android:viewportHeight="{size}" """.TrimEnd();
        var text = $"""
            <?xml version="1.0" encoding="utf-8"?>
            <!-- Made by tools/IconBuilder. -->
            <vector xmlns:android="http://schemas.android.com/apk/res/android" {attributes}>
              <path android:fillColor="#FFFFFFFF" android:fillType="evenOdd" android:pathData="{Svg.Data(path)}" />
            </vector>

            """;
        File.WriteAllText(Path.Combine(resources, "drawable", name + ".xml"), text.ReplaceLineEndings("\n"));
    }
}
