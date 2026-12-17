// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Controls.Pad3D;
using Dualsmith.Pad3D;

/// <summary>Maps each pixel of the static picture to a part of the controller, for mouse input.</summary>
static class ZoneMap
{
    private const int Width = PadPicture.MapWidth, Height = PadPicture.MapHeight;

    public static void Save(PadRenderer renderer, string file)
    {
        var pose = PadPicture.Pose(PadSkin.All[0]);
        var pieces = renderer.Pieces.ToList();
        var zones = new byte[Width * Height];

        for (var i = 0; i < zones.Length; i++)
        {
            // Pixel centre in the range -1 to 1, y pointing up.
            var x = (i % Width + 0.5f) / Width * 2 - 1;
            var y = 1 - (i / Width + 0.5f) / Height * 2;
            zones[i] = (byte)pose.ZoneAt(pieces, new Vector2(x, y), PadPicture.Width / (float)PadPicture.Height);
        }

        File.WriteAllBytes(file, zones);
        Console.WriteLine(string.Join(", ", zones.GroupBy(z => (PadZone)z).Select(g => $"{g.Key} {g.Count()}")));
    }
}
