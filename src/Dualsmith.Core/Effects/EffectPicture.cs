// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.Effects;

/// <summary>Small preview of a lighting effect.</summary>
public abstract class EffectPicture
{
    public const int Width = 320, Height = 80;

    /// <summary>Background colour.</summary>
    public static readonly (byte R, byte G, byte B) Dark = (20, 23, 38);

    /// <summary>BGRA, row by row.</summary>
    public byte[] Pixels { get; } = new byte[Width * Height * 4];

    /// <summary>False for effects that are drawn as a static gradient.</summary>
    public abstract bool Moves { get; }

    /// <param name="passed">Seconds since the last frame, 0 to only apply new settings.</param>
    public abstract void Draw(double passed);

    protected void Set(int x, int y, (byte R, byte G, byte B) c)
    {
        var i = (y * Width + x) * 4;
        Pixels[i] = c.B;
        Pixels[i + 1] = c.G;
        Pixels[i + 2] = c.R;
        Pixels[i + 3] = 255;
    }

    /// <summary>Copies the first row to all others.</summary>
    protected void RepeatFirstRow()
    {
        for (var y = 1; y < Height; y++)
        {
            Array.Copy(Pixels, 0, Pixels, y * Width * 4, Width * 4);
        }
    }
}
