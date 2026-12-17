// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Core.DualSense;

namespace Dualsmith.Pad3D;

// Dual: explains the name of the app. A white controller is in use, a black one is not. They collide and become one,
// which then shows everything it can do.
internal static partial class SecretPlays
{
    /// <summary>When they collide.</summary>
    public const float Collision = 3.45f;

    private const float
        Rush = 2.9f,  // when they start moving towards each other
        Gap = 9.4f,   // distance of each from the centre, in centimetres
        Width = 2.1f; // PadPose.Distance that shows both

    private static readonly PadSkin White = PadSkin.Find("white"), Black = PadSkin.Find("black");

    private static readonly Vector3 PlayLight = new(0.15f, 0.38f, 0.78f);

    private static readonly Blow[] DualBlows = [new(Collision, new(0, 1.6f, 2.5f), 260, IsRound: true)];

    /// <param name="usual">The user's controller.</param>
    public static PadTrick Dual(float t, PadPose usual) => t < Collision
        ? GetPair(t, usual)
        : GetMerged(t, usual.Skin, usual.Lightbar);

    // The user's controller stays in front and plays the matching role, the other one appears from behind it.
    private static PadTrick GetPair(float t, PadPose usual)
    {
        var apart = SmoothStep(0.1f, 1.2f, t) * (1 - MathF.Pow(Part((t - Rush) / (Collision - Rush)), 3));
        var sad = SmoothStep(1.1f, 1.9f, t) * (1 - SmoothStep(Rush - 0.3f, Rush, t));
        var isUnused = usual.Skin.IsDark;
        var away = 1 + (Width / usual.Distance - 1) * apart;

        var unused = new PadTrick
        {
            Skin = isUnused ? usual.Skin : Black,
            Light = usual.Lightbar * (1 - SmoothStep(0.2f, 0.8f, t)),
            Input = Hold(),
            Hat = isUnused ? usual.Hat : 0,
            Shift = new Vector3(Gap * apart, -0.7f * sad, 0),
            Yaw = -0.3f * apart,
            Pitch = 0.24f * sad,
            Away = away
        };
        return new PadTrick
        {
            Skin = isUnused ? White : usual.Skin,
            Light = Vector3.Lerp(usual.Lightbar, PlayLight, apart),
            Input = Hold(
                new Vector2(MathF.Cos(t * 1.9f), MathF.Sin(t * 1.9f)) * apart,
                new Vector2(MathF.Cos(t * 1.5f), -MathF.Sin(t * 1.5f)) * apart,
                apart > 0.5f ? GetPlayed(t) : Buttons.None),
            Hat = isUnused ? 0 : usual.Hat,
            Shift = new Vector3(-Gap * apart, MathF.Sin(t * 5) * 0.25f * apart, 0),
            Yaw = 0.3f * apart,
            Away = away,
            Second = unused,
            SecondIsBehind = !isUnused
        };
    }

    private static Buttons GetPlayed(float t)
    {
        ReadOnlySpan<Buttons> tour =
        [
            Buttons.Cross, Buttons.Circle, Buttons.Triangle, Buttons.Square, Buttons.DPadUp, Buttons.DPadRight,
            Buttons.DPadDown, Buttons.DPadLeft, Buttons.L1, Buttons.R1, Buttons.Touchpad
        ];
        var step = t / 0.6f;
        return step % 1 < 0.6f ? tour[(int)step % tour.Length] : Buttons.None;
    }

    private static PadTrick GetMerged(float time, PadSkin usual, Vector3 usualLight)
    {
        var t = time - Collision;
        var length = (float)PadSecrets.GetLength(Secret.Dual) - Collision;
        var awake = 1 - SmoothStep(length - 1.1f, length - 0.2f, t);
        var blow = MathF.Exp(-t * 8);
        // Shows the triggers behind the shell.
        var raise = 1.6f * SmoothStep(0.8f, 1.4f, t) * awake;
        var shell = Heat(PadPose.Linear(PadSkin.Rgb(usual.Shell)), MathF.Exp(-t * 1.5f));

        return new PadTrick
        {
            Shell = Vector3.Lerp(shell, Hottest, MathF.Exp(-t * 6) * 0.9f),
            Light = Vector3.Lerp(usualLight, HotLight, MathF.Exp(-t * 0.9f) * awake),
            Glow = piece => GetWave(piece) is { } order ? GetFlash(t, 0.25f + order * 0.13f) * awake : 0,
            Lift = piece => piece.Part == PadPart.Trigger ? new Vector3(0, raise, 0) : default,
            // Looks like haptics: a strong pulse, then two weaker ones.
            Shift = new Vector3(
                MathF.Sin(t * 95) * (Pulse(0) * 0.2f + Pulse(1.5f) * 0.08f + Pulse(2.6f) * 0.08f), -blow * 0.5f, 0),
            Yaw = MathF.Sin(t * 1.2f) * 0.32f * awake,
            Pitch = blow * 0.14f,
            Away = 1 - 0.05f * blow + 0.07f * SmoothStep(0.2f, 1.2f, t) * awake,
            Time = time,
            Blows = DualBlows
        };

        float Pulse(float at) => t < at ? 0 : MathF.Exp((at - t) * 5);
    }

    private static float GetFlash(float t, float from) =>
        SmoothStep(from, from + 0.12f, t) * (0.4f + 0.6f * MathF.Exp((from - t) * 1.6f));

    // The parts light up from the centre outwards.
    private static int? GetWave(PadPiece piece) => piece.Part switch
    {
        PadPart.PS or PadPart.Mute or PadPart.Body => 0,
        PadPart.Touchpad or PadPart.Stick => 1,
        PadPart.Create or PadPart.Options => 2,
        PadPart.DPad or (>= PadPart.Cross and <= PadPart.Triangle) => 3,
        PadPart.Bumper => 4,
        PadPart.Trigger => 5,
        _ => null
    };

    // Multiplies instead of adding, as white paint would turn violet on its way to blue.
    private static Vector3 Heat(Vector3 paint, float heat) => new(
        Mix(paint.X, Hot.X, heat), Mix(paint.Y, Hot.Y, heat), Mix(paint.Z, Hot.Z, heat));

    private static float Mix(float paint, float hot, float heat) => MathF.Pow(paint, 1 - heat) * MathF.Pow(hot, heat);
}
