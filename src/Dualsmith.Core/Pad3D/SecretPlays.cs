// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;

namespace Dualsmith.Pad3D;

/// <summary>
/// Animations of <see cref="PadSecrets"/>. The website uses the same values. Times are in seconds from the start.
/// </summary>
internal static partial class SecretPlays
{
    // Forge: the controller heats up, three blows turn it into chrome, it spins while cooling down and changes back
    // after a few seconds.

    // When it changes back from chrome.
    private const float Unmade = 9.2f;

    private const int ForgeSparks = 110;

    private static readonly Blow[] ForgeBlows =
    [
        new(1.1f, new(-2.6f, 2.2f, 2.5f), ForgeSparks),
        new(1.65f, new(3, 2.2f, 2.5f), ForgeSparks),
        new(2.2f, new(0, 2.2f, 2.5f), ForgeSparks)
    ];

    // Glowing metal: blue, and almost white under the hammer. Emission values, brighter than any paint.
    private static readonly Vector3 Hot = new(0.03f, 0.42f, 2.6f), Hottest = new(1.6f, 2.6f, 4);

    private static readonly Vector3 HotLight = new(0.5f, 0.78f, 1);

    private static readonly PadSkin Chrome =
        new("", "", 0xC9CDD6, 0x1D1D20, 0x141416, 0xE4E4E8, Finish: PadFinish.Chrome);

    public static PadTrick Forge(float t, PadSkin usual, Vector3 usualLight)
    {
        var made = ForgeBlows[^1].At;
        var isChrome = t >= made && t < Unmade;
        var skin = isChrome ? Chrome : usual;

        var first = SmoothStep(0, 1, t) * (1 - SmoothStep(made + 0.2f, made + 2, t));
        var second = SmoothStep(Unmade - 0.8f, Unmade, t) * (1 - SmoothStep(Unmade, Unmade + 1, t));
        var heat = MathF.Max(first, second);
        var paint = PadPose.Linear(PadSkin.Rgb(skin.Shell));
        var shell = Vector3.Lerp(Vector3.Lerp(paint, Hot, heat), Hottest, GetScatter(t, 7) * 0.75f);

        // The lightbar follows the heat, then moves between blue and green. Starts and ends with the original colour.
        var (r, g, b) = LightEffects.Hsv(0.5 + 0.1 * Math.Sin(t * 1.3));
        var light = Vector3.Lerp(new Vector3(r, g, b) / 255, HotLight, heat);
        var length = (float)PadSecrets.GetLength(Secret.Forge);
        light = Vector3.Lerp(usualLight, light, SmoothStep(0, 0.6f, t) * (1 - SmoothStep(length - 0.6f, length, t)));

        var turns = 2 * SmoothStep(made + 0.2f, made + 2.8f, t) + SmoothStep(Unmade - 0.9f, Unmade + 0.9f, t);
        var blow = GetScatter(t, 9);
        // Above it for the hammer.
        var room = SmoothStep(0, 0.6f, t) * (1 - SmoothStep(made + 0.4f, made + 2, t));
        return new PadTrick
        {
            Skin = skin,
            Shell = shell,
            Light = light,
            Yaw = turns * MathF.Tau,
            Pitch = blow * 0.16f,
            Shift = new Vector3(0, -blow * 0.55f - room, 0),
            Away = 1 + 0.15f * room,
            Time = t,
            Blows = ForgeBlows,
            HasHammer = true
        };
    }

    // 1 at every strike, then decays quickly.
    private static float GetScatter(float t, float speed) =>
        ForgeBlows.Max(b => t < b.At ? 0 : MathF.Exp((b.At - t) * speed));

    // Apart: all buttons fly out, float for a moment and return one by one.

    private const float
        Out = 0.45f,   // duration of flying out
        Back = 3.6f,   // when the first one returns
        Every = 0.09f, // delay between them
        Home = 0.28f;  // duration of the return

    public static PadTrick Apart(float t, bool hasHat)
    {
        var count = hasHat ? HatOrder + 1 : HatOrder;
        // Impulse of the last one that has arrived.
        var blow = 0f;
        for (var i = 0; i < count; i++)
        {
            var since = t - (Back + i * Every + Home);
            blow = since < 0 ? blow : MathF.Max(blow, MathF.Exp(-since * 14));
        }

        var isOut = Part(t / 0.8f) * (1 - Part((t - Back) / (count * Every + Home)));
        return new PadTrick
        {
            Lift = piece => GetLift(piece, t),
            Yaw = MathF.Sin(t * 1.1f) * 0.42f * isOut,
            Pitch = 0.12f * isOut,
            Shift = new Vector3(0, -blow * 0.1f - 0.9f * isOut, 0),
            Away = 1 + 0.3f * isOut
        };
    }

    private const int HatOrder = 19;

    // The position in the return order. The clear cap of a button moves together with it. Null if the part never comes
    // out.
    private static int? GetOrder(PadPiece piece)
    {
        var right = piece.Side > 0 ? 1 : 0;
        return piece.Part switch
        {
            PadPart.Stick => right,
            PadPart.DPad => 2 + piece.Side,
            >= PadPart.Cross and <= PadPart.Triangle => 6 + (piece.Part - PadPart.Cross),
            >= PadPart.Create and <= PadPart.Mute => 10 + (piece.Part - PadPart.Create),
            PadPart.Bumper => 14 + right,
            PadPart.Trigger => 16 + right,
            PadPart.Touchpad => 18,
            PadPart.Hat => HatOrder,
            _ => null
        };
    }

    private static Vector3 GetLift(PadPiece piece, float t)
    {
        if (GetOrder(piece) is not { } order) return default;

        // Towards the user, but triggers and bumpers move up. In centimetres.
        var (up, forward) = piece.Part switch
        {
            PadPart.Stick => (0, 3.4f),
            PadPart.Touchpad => (0.9f, 2.4f),
            PadPart.Bumper => (1.5f, 0.6f),
            PadPart.Trigger => (2.4f, -0.4f),
            PadPart.Hat => (2.2f, 2.6f),
            _ => (0, 4.2f)
        };
        var middle = (piece.Min + piece.Max) / 2;
        var back = Part((t - Back - order * Every) / Home);
        var far = Jump(t / Out) * (1 - back * back);
        var floats = MathF.Sin(t * 2.4f + order * 1.7f) * 0.22f;
        return new Vector3(middle.X * 0.22f, up + (middle.Y - 1) * 0.28f + floats, forward) * far;
    }

    // Overshoots the target and returns.
    private static float Jump(float part)
    {
        var v = Part(part) - 1;
        return 1 + 2.7f * v * v * v + 1.7f * v * v;
    }

    // Dizzy: the controller spins, sways and rolls its sticks independently.

    private const float
        Spin = 2.2f,     // duration of the spin
        SpinRounds = 3,
        Recovers = 1.6f; // duration of the recovery

    public static PadTrick Dizzy(float t)
    {
        var way = Part(t / Spin);
        var spin = (1 - MathF.Pow(1 - way, 3)) * SpinRounds * MathF.Tau;
        var length = (float)PadSecrets.GetLength(Secret.Dizzy);
        var sick = Part(t / 0.4f) * Part((length - 0.3f - t) / Recovers);
        var after = sick * way;

        return new PadTrick
        {
            Input = Hold(Eye(t * 7.5f, 1), Eye(1 - t * 6.1f, 0.9f)),
            Yaw = spin + MathF.Sin(t * 2.3f) * 0.34f * after,
            Pitch = MathF.Sin(t * 3.1f + 1) * 0.2f * after,
            Shift = new Vector3(MathF.Sin(t * 1.7f) * 0.7f, MathF.Cos(t * 2.6f) * 0.35f, 0) * after
        };

        Vector2 Eye(float angle, float squint) => new Vector2(MathF.Cos(angle), MathF.Sin(angle) * squint) * sick;
    }

    /// <param name="left">Stick position, -1..1.</param>
    /// <param name="right">Same for the right stick.</param>
    private static InputState Hold(Vector2 left = default, Vector2 right = default, Buttons buttons = Buttons.None)
    {
        return new InputState
        {
            LeftX = Raw(left.X), LeftY = Raw(-left.Y), RightX = Raw(right.X), RightY = Raw(-right.Y), Buttons = buttons
        };

        static byte Raw(float v) => (byte)Math.Clamp(127.5f + v * 127.5f, 0, 255);
    }

    private static float Part(float x) => Math.Clamp(x, 0, 1);

    // Smoothstep from 0 at "from" to 1 at "to".
    internal static float SmoothStep(float from, float to, float t)
    {
        var part = Part((t - from) / (to - from));
        return part * part * (3 - 2 * part);
    }
}
