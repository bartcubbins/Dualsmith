// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;

namespace Dualsmith.Pad3D;

/// <summary>Layout of the static pictures. The included ones are rendered by tools/PadPictures.</summary>
public static class PadPicture
{
    public const int Width = 1050, Height = 700;
    public const int MapWidth = 150, MapHeight = 100;

    /// <summary>Size of the small picture for notifications.</summary>
    public const int NoticeSide = 192;

    /// <summary>See <see cref="PadPose.Distance"/>.</summary>
    public const float Distance = 1.12f;

    private static byte[]? _zones;

    /// <summary>Default pose, no buttons pressed.</summary>
    public static PadPose Pose(PadSkin skin)
    {
        var pose = new PadPose
        {
            Skin = skin,
            Distance = Distance,
            Rotation = new PadOrbit().Step(1, 1, default, null)
        };
        pose.Follow(new InputState { LeftX = 128, LeftY = 128, RightX = 128, RightY = 128 }, [], 1);
        return pose;
    }

    /// <param name="x">0..1 from the left edge of the picture.</param>
    /// <param name="y">0..1 from the top.</param>
    public static PadZone ZoneAt(double x, double y)
    {
        if (x is not (>= 0 and < 1) || y is not (>= 0 and < 1)) return PadZone.None;

        if (_zones == null)
        {
            using var stream = typeof(PadPicture).Assembly.GetManifestResourceStream("Zones.bin")!;
            var zones = new byte[MapWidth * MapHeight];
            stream.ReadExactly(zones);
            _zones = zones;
        }

        return (PadZone)_zones[(int)(y * MapHeight) * MapWidth + (int)(x * MapWidth)];
    }
}
