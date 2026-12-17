// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using Dualsmith.Controls.Pad3D;
using Dualsmith.Pad3D;

/// <summary>The controller for the store pictures, without the PlayStation logo on the PS button.</summary>
static class StorePicture
{
    private const int Width = 2400, Height = 1600;

    public static void Save(PadRenderer renderer, string file)
    {
        var pose = PadPicture.Pose(PadSkin.Find("black"));
        pose.Distance = 1;
        // Front view with the blue of the website.
        pose.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -0.02f);
        pose.Lightbar = new Vector3(0.15f, 0.38f, 0.78f);
        pose.PlayerLeds = 4;

        using var pad = StillPicture.ToBitmap(renderer.Read(pose, Width, Height, false), Width, Height);
        var box = StillPicture.GetBounds(pad);
        CoverSign(pad, box);

        using var cut = pad.Clone(box, pad.PixelFormat);
        cut.Save(file, ImageFormat.Png);
    }

    // Covers the logo with the plain shell next to it. box: bounds of the controller.
    private static void CoverSign(Bitmap pad, Rectangle box)
    {
        var sign = new Rectangle(
            box.X + (int)(box.Width * 0.46f),
            box.Y + (int)(box.Height * 0.45f),
            (int)(box.Width * 0.08f),
            (int)(box.Height * 0.105f));
        using var beside = pad.Clone(new Rectangle(sign.X - 6, sign.Y, 4, sign.Height), pad.PixelFormat);

        using var g = Graphics.FromImage(pad);
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(beside, sign);
    }
}
