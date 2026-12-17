// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Dualsmith.Pad3D;

namespace Dualsmith.Core.Overlay;

/// <summary>
/// One frame for the overlay page, containing ready-to-use shader constants: first the global ones, then four per
/// piece. Overlay.html reads them in the same order.
/// </summary>
public static class OverlayFrame
{
    public const int CommonFloats = 96, PieceFloats = 28;

    private static readonly Lazy<PadPiece[]> Bounds = new(() => SortByMaterial(new PadModel().Pieces.Select(p => p with
    {
        Vertices = [],
        Indices = []
    })));

    /// <summary>All pieces without their vertices, in drawing order. Transparent plastic comes last.</summary>
    public static IReadOnlyList<PadPiece> Pieces => Bounds.Value;

    private static PadPiece[] SortByMaterial(IEnumerable<PadPiece> pieces) =>
        pieces.OrderBy(p => p.Alpha < 1).ToArray();

    /// <param name="aspect">Aspect ratio of the page.</param>
    public static byte[] Pack(PadPose pose, IReadOnlyList<PadPiece> pieces, float aspect)
    {
        var data = new byte[(CommonFloats + pieces.Count * PieceFloats) * sizeof(float)];
        var rest = data.AsSpan();
        var (eye, viewProj) = pose.Camera(aspect);
        var body = pose.Body;
        var (shadowAt, shadow, slots) = pose.Wall(aspect);

        Append(ref rest, viewProj);
        foreach (var (_, value) in pose.Values(eye))
        {
            Append(ref rest, value);
        }

        Append(ref rest, new Vector4(pose.WallSize(aspect), pose.Behind == PadBehind.Nothing ? 0 : 1, 0));
        Append(ref rest, new Vector4(shadowAt, 0, 0));
        Append(ref rest, shadow);
        Append(ref rest, slots);

        var accent = PadPose.Linear(pose.Accent);
        foreach (var piece in pieces)
        {
            var (move, pressed) = pose.Animate(piece);
            Append(ref rest, move * body);
            Append(ref rest, new Vector4(accent, pressed));
            Append(ref rest, new Vector4((piece.Min + piece.Max) / 2, 0) { W = (piece.Max.X - piece.Min.X) / 2 });
            Append(ref rest, new Vector4((int)piece.Part, pose.Touchpad, pose.MuteLed, piece.Alpha));
        }

        return data;
    }

    private static void Append<T>(ref Span<byte> rest, T value) where T : unmanaged
    {
        MemoryMarshal.Write(rest, in value);
        rest = rest[Unsafe.SizeOf<T>()..];
    }
}
