// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Core.Settings;

namespace Dualsmith.Pad3D;

/// <summary>A snowflake in page coordinates.</summary>
/// <param name="Turn">In radians.</param>
/// <param name="IsStar">Close flakes are drawn with six arms, the others as soft dots.</param>
public readonly record struct Flake(Vector2 At, float Radius, float Turn, float Strength, bool IsStar);

/// <summary>
/// Snow on the home page around New Year. Drawn over <see cref="Waves"/> and using the same time. Must match the
/// implementation in Pad.hlsl.
/// </summary>
public static class Snow
{
    // Area per flake.
    private const float PlacePerFlake = 6500;
    private const int Min = 40, Max = 320;
    private const int StarEvery = 8;
    // Flakes appear and disappear outside of the page.
    private const float Margin = 14;

    /// <summary>Branches of a snowflake with radius 1: start and length.</summary>
    public static readonly (float From, float Length)[] Branches = [(0.42f, 0.3f), (0.7f, 0.2f)];

    public const float ArmWidth = 0.11f;

    /// <summary>White on a dark page, tinted on a light one.</summary>
    public static Vector3 GetColor(bool isDark) => (isDark ? new Vector3(232, 241, 255) : new(122, 156, 204)) / 255;

    /// <summary>15 December to 14 January, the Old New Year.</summary>
    public static bool IsSeason(DateTime day) => day is { Month: 12, Day: >= 15 } or { Month: 1, Day: <= 14 };

    public static bool IsSnowing(AppSettings settings) =>
        settings is { Snow: true, SimpleMode: false } && IsSeason(DateTime.Now);

    public static int CountFor(float width, float height) =>
        (int)Math.Clamp(width * height / PlacePerFlake, Min, Max);

    public static Flake GetFlake(int number, float width, float height, float time)
    {
        var isStar = number % StarEvery == 0;
        // Distant flakes are smaller, slower, fainter and more frequent.
        var near = isStar ? 0.6f + 0.4f * Random(number, 1) : MathF.Pow(Random(number, 1), 1.6f);
        var fall = Random(number, 2) + time * (13 + 25 * near) / (height + 2 * Margin);
        var sway = (6 + 12 * near) * MathF.Sin(time * (0.25f + 0.35f * Random(number, 3)) + 6.28f * Random(number, 4));
        // Light wind.
        var side = Random(number, 5) + (sway + time * 5 * near) / (width + 2 * Margin);

        return new Flake(
            new Vector2(Part(side) * (width + 2 * Margin), Part(fall) * (height + 2 * Margin)) - new Vector2(Margin),
            isStar ? 5 + 5 * Random(number, 6) : 1.1f + 1.9f * near,
            6.28f * Random(number, 7) + time * (Random(number, 8) - 0.5f) * 0.7f,
            0.22f + 0.5f * near,
            isStar);
    }

    private static float Part(float x) => x - MathF.Floor(x);

    // A pseudo-random number 0..1 that stays the same for each flake.
    private static float Random(int number, int what) =>
        Part(MathF.Sin(number * 12.9898f + what * 78.233f) * 43758.547f);
}
