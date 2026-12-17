// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;

/// <summary>
/// The face buttons and the D-pad. In the source model each has a thin clear cap above a base, which is visible from the
/// side. Here each button is a single body that ends inside the shell. The shaders draw it as clear plastic with the
/// symbol at the bottom, see ClearButton in Pad.hlsl.
/// </summary>
static class ClearButtons
{
    private static readonly string[] FaceButtons = ["Cross", "Circle", "Square", "Triangle"];

    // In centimetres from here on.

    // The buttons of the source model stand out too far.
    private const float Sink = 0.06f;
    // How far the walls go down in addition, enough for the hole of the circle, where the shell slopes most.
    private const float WallDepth = 0.3f;
    // Vertices this close to the underside belong to its rounded edge. The upper edge is 0.03 away.
    private const float EdgeHeight = 0.02f;

    /// <summary>Replaces caps and bases.</summary>
    public static void MakeSolid(List<Piece> pieces)
    {
        pieces.RemoveAll(p => !p.IsClear && (p.PartName == "DPad" || FaceButtons.Contains(p.PartName)));
        for (var i = 0; i < pieces.Count; i++)
        {
            if (pieces[i].IsClear)
            {
                // The caps of the D-pad are deep enough, but their normals have flaws in the corners.
                var mesh = pieces[i].PartName == "DPad" ? Smooth(pieces[i].Mesh) : Lower(pieces[i].Mesh);
                pieces[i] = pieces[i] with { Alpha = 1, Mesh = mesh };
            }
        }
    }

    // Every normal becomes the mean of the triangles around it, large ones count more.
    private static GltfPiece Smooth(GltfPiece mesh)
    {
        var sums = new Dictionary<Vector3, Vector3>();
        foreach (var t in mesh.Index.Chunk(3))
        {
            var (a, b, c) = (mesh.Position[t[0]], mesh.Position[t[1]], mesh.Position[t[2]]);
            foreach (var corner in (ReadOnlySpan<Vector3>)[a, b, c])
            {
                sums[corner] = sums.GetValueOrDefault(corner) + Vector3.Cross(b - a, c - a);
            }
        }

        return mesh with { Normal = [.. mesh.Position.Select(v => Vector3.Normalize(sums[v]))] };
    }

    // The walls are vertical, although the buttons face slightly outwards.
    private static GltfPiece Lower(GltfPiece mesh)
    {
        var underside = mesh.Position.Where((_, i) => mesh.Normal[i].Z < -0.5f).ToArray();
        return mesh with
        {
            Position = [.. mesh.Position.Select(v => v - Vector3.UnitZ * (IsLow(v) ? Sink + WallDepth : Sink))],
        };

        bool IsLow(Vector3 v)
        {
            var below = underside.MinBy(u => Vector2.DistanceSquared(u.AsVector2(), v.AsVector2()));
            return v.Z - below.Z < EdgeHeight;
        }
    }
}
