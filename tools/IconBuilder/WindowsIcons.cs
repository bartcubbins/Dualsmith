// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Drawing;

/// <summary>The window icon and the two tray icons, each as .ico with all sizes.</summary>
static class WindowsIcons
{
    // 16, 24 and 32 pixels at every display scale from 100 to 400 %, and 256.
    private static readonly int[] Sizes = [16, 20, 24, 28, 30, 32, 36, 40, 42, 48, 56, 60, 64, 72, 80, 96, 128, 256];

    public static void Create(string folder)
    {
        WriteIcon(Path.Combine(folder, "WindowIcon.ico"), Sizes.Select(AppIcon.Sharp));

        // Matches the other icons in the notification area.
        var tray = Sizes.Where(s => s <= 64).Select(s => new TrayIcon(s)).ToArray();
        WriteIcon(Path.Combine(folder, "TrayLight.ico"), tray.Select(t => t.Draw(Color.White)));
        WriteIcon(Path.Combine(folder, "TrayDark.ico"), tray.Select(t => t.Draw(Color.FromArgb(28, 28, 28))));
    }

    // The .ico format: a directory followed by the pictures as PNG.
    private static void WriteIcon(string path, IEnumerable<Bitmap> pictures)
    {
        const int headLength = 6, entryLength = 16;
        var files = pictures.Select(p => (p.Width, Data: Pictures.ToPng(p))).ToArray();
        using var file = new BinaryWriter(File.Create(path));
        file.Write((short)0);
        // Type: icon.
        file.Write((short)1);
        file.Write((short)files.Length);

        var offset = headLength + entryLength * files.Length;
        foreach (var (size, data) in files)
        {
            file.Write((byte)size); // 256 is stored as 0
            file.Write((byte)size);
            file.Write((short)0);   // no palette
            file.Write((short)1);   // planes
            file.Write((short)32);  // bits per pixel
            file.Write(data.Length);
            file.Write(offset);
            offset += data.Length;
        }

        foreach (var (_, data) in files)
        {
            file.Write(data);
        }
    }
}
