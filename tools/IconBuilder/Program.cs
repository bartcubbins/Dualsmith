// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

// Creates all versions of the icon from the shapes in AppIcon.cs:
//   IconBuilder <Assets folder>          the icons of the Windows app and the tiles of its Store package
//   IconBuilder --design <folder>        the icon itself: SVG, PSD with layers and big PNG
//   IconBuilder --setup <folder>         the icon in the window of the installer
//   IconBuilder --android <Resources>    the icons of the Android app
switch (args)
{
    case ["--design", var folder]:
        DesignFiles.Create(folder);
        break;
    case ["--setup", var folder]:
        // Image in the corner of the installer window, 58 pixels at 100 %.
        foreach (var size in new[] { 58, 73, 87, 102, 116, 145, 174 })
        {
            Pictures.Save(AppIcon.Sharp(size), folder, $"icon-{size}.png");
        }

        break;
    case ["--android", var folder]:
        AndroidIcons.Create(folder);
        break;
    case [var folder]:
        WindowsIcons.Create(folder);
        PackageTiles.Create(folder);
        break;
    default:
        Console.WriteLine("Usage: IconBuilder [--design | --setup | --android] <folder>");
        break;
}
