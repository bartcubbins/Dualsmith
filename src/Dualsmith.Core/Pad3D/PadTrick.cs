// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Core.DualSense;

namespace Dualsmith.Pad3D;

/// <summary>Current effect of an easter egg from <see cref="PadSecrets"/>.</summary>
public sealed record PadTrick
{
    public Vector3 Shift { get; init; }

    /// <summary>Extra rotation in radians.</summary>
    public float Yaw { get; init; }
    public float Pitch { get; init; }

    /// <summary>Distance multiplier.</summary>
    public float Away { get; init; } = 1;

    /// <summary>Null keeps the current skin.</summary>
    public PadSkin? Skin { get; init; }

    /// <summary>Overrides the shell colour, linear RGB.</summary>
    public Vector3? Shell { get; init; }

    /// <summary>Lightbar colour, sRGB 0..1.</summary>
    public Vector3? Light { get; init; }

    /// <summary>Replaces the input of the real controller.</summary>
    public InputState? Input { get; init; }

    /// <summary>Overrides <see cref="PadPose.Hat"/>.</summary>
    public float? Hat { get; init; }

    /// <summary>Offset of a piece from its normal position.</summary>
    public Func<PadPiece, Vector3>? Lift { get; init; }

    /// <summary>Highlight of a piece, 0..1.</summary>
    public Func<PadPiece, float>? Glow { get; init; }

    /// <summary>A second controller in the same picture.</summary>
    public PadTrick? Second { get; init; }
    public bool SecondIsBehind { get; init; }

    /// <summary>Seconds since the start, for <see cref="Blows"/>.</summary>
    public float Time { get; init; }

    /// <summary>Blows that make <see cref="Sparks"/>, in order.</summary>
    public IReadOnlyList<Blow> Blows { get; init; } = [];

    /// <summary>The blows come from a <see cref="Hammer"/>.</summary>
    public bool HasHammer { get; init; }
}

/// <summary>A blow that makes sparks.</summary>
/// <param name="At">Time in seconds.</param>
/// <param name="Place">In centimetres from the centre of the controller. Does not rotate with it.</param>
/// <param name="Count">Number of sparks.</param>
/// <param name="IsRound">The sparks fly in all directions instead of only upwards.</param>
public sealed record Blow(float At, Vector3 Place, int Count, bool IsRound = false);
