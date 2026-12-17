// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.IO;

// Creates the icon font of the app from design/app-icons/*.svg (20 x 20, "code-name.svg"):
//   dotnet run --project tools/IconFontBuilder
// The code points match Segoe Fluent Icons, which is the fallback for missing glyphs.
var root = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
var target = Path.Combine(root, "src", "Dualsmith.Windows", "Assets", "Icons.ttf");

var signs = Directory.GetFiles(Path.Combine(root, "design", "app-icons"), "*.svg")
    .Select(SvgSign.Read)
    .OrderBy(s => s.Code)
    .ToArray();
File.WriteAllBytes(target, new SignFont("Dualsmith Icons", signs).ToBytes());
Console.WriteLine($"{signs.Length} signs, {new FileInfo(target).Length / 1024} KB: {target}");
