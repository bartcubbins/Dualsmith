// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;

namespace Dualsmith.Pad3D;

/// <summary>Gradient preview of a skin for small areas, starting in the upper left corner.</summary>
public static class PaintSample
{
    private const int White = 0xFFFFFF, Black = 0;

    private static readonly Vector2 Down = new(0, 1), Across = new(1, 1);

    /// <returns>End of the gradient, 0..1, and its colours.</returns>
    public static (Vector2 End, (double At, int Color)[] Stops) Of(PadSkin skin) => skin.Finish switch
    {
        PadFinish.Gloss => (Down,
        [
            (0, Mix(skin.Shell, White, 0.55)), (0.42, Mix(skin.Shell, White, 0.18)), (0.45, skin.Shell),
            (1, Mix(skin.Shell, Black, 0.2))
        ]),
        PadFinish.Metallic => (Across,
        [
            (0, Mix(skin.Shell, Black, 0.35)), (0.35, Mix(skin.Shell, White, 0.45)), (0.6, skin.Shell),
            (1, Mix(skin.Shell, Black, 0.35))
        ]),
        PadFinish.Chameleon => (Across, [(0.1, skin.Shell), (0.9, skin.Second)]),
        PadFinish.Chrome => (Down,
        [
            (0, Mix(skin.Shell, Black, 0.35)), (0.48, Mix(skin.Shell, White, 0.85)),
            (0.52, Mix(skin.Shell, Black, 0.75)), (1, Mix(skin.Shell, White, 0.1))
        ]),
        PadFinish.Fade => (Down, [(0.15, skin.Shell), (0.9, skin.Second)]),
        _ => (Down, [(0, skin.Shell), (1, skin.Shell)])
    };

    private static int Mix(int from, int to, double part)
    {
        int Channel(int shift)
        {
            var (a, b) = (from >> shift & 255, to >> shift & 255);
            return (int)Math.Round(a + (b - a) * part) << shift;
        }

        return Channel(16) | Channel(8) | Channel(0);
    }
}
