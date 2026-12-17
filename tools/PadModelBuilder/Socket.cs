// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;

/// <summary>
/// The USB-C port. The source model only has a rough dent there, so it is rebuilt with the standard dimensions: a steel
/// shell of 8.94 x 3.26 mm, an opening of 8.34 x 2.56 mm and a tongue with twelve contacts on each side.
/// </summary>
sealed class Socket
{
    // Material of a surface, which the shaders read from the texture coordinates.
    private enum SurfaceMaterial { Shell, Steel, Black, Gold }

    // In centimetres from here on. Coordinates are horizontal, vertical and depth below the shell.

    // Thickness of the plastic around the steel.
    private const float WallDepth = 0.05f;
    private const float SteelDepth = 0.02f, SteelWidth = 0.032f, SteelEdge = 0.009f;
    private const float Bottom = 0.5f;
    private const float SteelStraight = 0.284f, SteelRadius = 0.163f;
    private const float TongueWidth = 0.334f, TongueHeight = 0.035f, TongueDepth = 0.07f, TongueEdge = 0.012f;

    private readonly Vector3 _middle, _up, _out;
    private readonly List<Vector3> _position = [], _normal = [];
    private readonly List<Vector2> _uv = [];
    private readonly List<int> _index = [];

    /// <summary>Replaces the original port of the body.</summary>
    public static void Replace(List<Piece> pieces)
    {
        var old = pieces.FindIndex(p => p is { PartName: "Body" } && Piece.Materials[p.Material] == "controls");
        var shell = pieces.Find(p => p is { PartName: "Body" } && Piece.Materials[p.Material] == "shell")!;

        pieces[old] = pieces[old] with { Mesh = RemoveVertices(pieces[old].Mesh, IsInSocket) };
        pieces.Add(Piece.Create("Socket", pieces[old].Material, new Socket(FindHole(shell)).Mesh()));
    }

    private static bool IsInSocket(Vector3 v) =>
        MathF.Abs(v.X) < 0.64f && v is { Y: > 4.4f and < 4.86f, Z: > 0.66f and < 1.18f };

    private static GltfPiece RemoveVertices(GltfPiece mesh, Predicate<Vector3> isGone)
    {
        var stays = Enumerable.Range(0, mesh.Position.Length).Where(i => !isGone(mesh.Position[i])).ToArray();
        var place = new int[mesh.Position.Length];
        for (var i = 0; i < stays.Length; i++)
        {
            place[stays[i]] = i;
        }

        return mesh with
        {
            Position = [.. stays.Select(i => mesh.Position[i])],
            Normal = [.. stays.Select(i => mesh.Normal[i])],
            Tangent = [.. stays.Select(i => mesh.Tangent[i])],
            Uv = [.. stays.Select(i => mesh.Uv[i])],
            Index =
            [
                .. mesh.Index.Chunk(3).Where(t => !t.Any(i => isGone(mesh.Position[i]))).SelectMany(t => t)
                    .Select(i => place[i])
            ],
        };
    }

    // The vertices around the hole in the shell, in order.
    private static Vector3[] FindHole(Piece shell)
    {
        // Boundary edges belong to a single triangle, all others to two. Vertices may be duplicated.
        var edges = shell.Triangles
            .SelectMany(t => new[] { (t.A, t.B), (t.B, t.C), (t.C, t.A) })
            .Where(e => IsInSocket(e.Item1) && IsInSocket(e.Item2))
            // Ignore the direction.
            .GroupBy(e => (Vector3.Min(e.Item1, e.Item2), Vector3.Max(e.Item1, e.Item2)))
            .Where(g => g.Count() == 1)
            .SelectMany(g => new[] { g.First().Item1, g.First().Item2 })
            .Distinct()
            .ToArray();

        var middle = edges.Aggregate(Vector3.Add) / edges.Length;
        return [.. edges.OrderBy(v => MathF.Atan2(v.Z - middle.Z, v.X))];
    }

    private Socket(Vector3[] hole)
    {
        var (low, high) = (hole.MinBy(v => v.Z), hole.MaxBy(v => v.Z));
        _middle = (low + high) / 2 * new Vector3(0, 1, 1);
        _up = Vector3.Normalize((high - low) * new Vector3(0, 1, 1));
        _out = new Vector3(0, _up.Z, -_up.Y);

        AddWall(hole);
        AddSteel();
        AddTongue();
    }

    private Vector3 Place(float across, float up, float deep) =>
        _middle + Vector3.UnitX * across + _up * up - _out * deep;

    private Vector3 ToLocal(Vector3 v) => Vector3.Normalize(Vector3.UnitX * v.X + _up * v.Y + _out * v.Z);

    // The thickness of the shell and the dark gap around the steel.
    private void AddWall(Vector3[] hole)
    {
        for (var i = 0; i < hole.Length; i++)
        {
            var (a, b) = (hole[i], hole[(i + 1) % hole.Length]);
            var normal = Vector3.Normalize(Vector3.Cross(b - a, _out));
            if (Vector3.Dot(normal, _middle - a) < 0)
            {
                normal = -normal;
            }

            var deep = _out * -WallDepth;
            AddQuad(SurfaceMaterial.Shell, [a, b, b + deep, a + deep], [normal, normal, normal, normal]);
        }

        AddRing(SurfaceMaterial.Black, (0.04f, WallDepth, 0, 1), (-0.01f, WallDepth, 0, 1), 1);
    }

    private void AddSteel()
    {
        const float outside = SteelDepth + SteelEdge, inside = SteelWidth - SteelEdge;

        // Around the rim, then down to the bottom.
        AddRing(SurfaceMaterial.Steel, (0, WallDepth, 1, 0), (0, outside, 1, 0), 1);
        AddRing(SurfaceMaterial.Steel, (0, outside, 1, 0), (-SteelEdge, SteelDepth, 0, 1), 1);
        AddRing(SurfaceMaterial.Steel, (-SteelEdge, SteelDepth, 0, 1), (-inside, SteelDepth, 0, 1), 1);
        AddRing(SurfaceMaterial.Steel, (-inside, SteelDepth, 0, 1), (-SteelWidth, outside, -1, 0), 1);
        AddRing(SurfaceMaterial.Steel, (-SteelWidth, outside, -1, 0), (-SteelWidth, Bottom, -1, 0), 6);
        AddRing(SurfaceMaterial.Black, (-SteelWidth, Bottom, 0, 1), (-SteelRadius, Bottom, 0, 1), 1);
    }

    // A band around the socket.
    // from: start of the wall: distance from the steel shell, depth, and normal (outwards and out of the port).
    // parts: number of segments. Occlusion is stored per vertex, so deep walls need more of them.
    private void AddRing(
        SurfaceMaterial stuff,
        (float Wider, float Deep, float Away, float Out) from,
        (float Wider, float Deep, float Away, float Out) to,
        int parts)
    {
        // Per rounded end.
        const int corners = 24;

        Vector2 Direction(int i)
        {
            var angle = MathF.PI * (i % (corners + 1)) / corners - MathF.PI / 2;
            return new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (i <= corners ? 1 : -1);
        }

        for (var part = 0; part < parts; part++)
        {
            var (top, bottom) = (Interpolate(part), Interpolate(part + 1));
            for (var i = 0; i < 2 * (corners + 1); i++)
            {
                var next = (i + 1) % (2 * (corners + 1));
                AddQuad(
                    stuff,
                    [At(i, top), At(next, top), At(next, bottom), At(i, bottom)],
                    [Normal(i, top), Normal(next, top), Normal(next, bottom), Normal(i, bottom)]);
            }
        }

        Vector4 Interpolate(int part) => Vector4.Lerp(
            new Vector4(from.Wider, from.Deep, from.Away, from.Out),
            new Vector4(to.Wider, to.Deep, to.Away, to.Out),
            part / (float)parts);

        Vector3 At(int i, Vector4 ring)
        {
            var p = Direction(i) * (SteelRadius + ring.X);
            return Place(p.X + (i <= corners ? SteelStraight : -SteelStraight), p.Y, ring.Y);
        }

        Vector3 Normal(int i, Vector4 ring) => ToLocal(new Vector3(Direction(i) * ring.Z, ring.W));
    }

    private void AddTongue()
    {
        const float width = TongueWidth, height = TongueHeight, edge = TongueEdge;
        const float front = TongueDepth, side = TongueDepth + edge;

        // The end facing the cable.
        AddFlat(SurfaceMaterial.Black, Vector3.UnitZ,
            (-width + edge, height - edge, front), (width - edge, height - edge, front),
            (width - edge, edge - height, front), (edge - width, edge - height, front));

        foreach (var up in new[] { 1, -1 })
        {
            AddFlat(SurfaceMaterial.Black, new Vector3(0, up, 1),
                (-width + edge, up * (height - edge), front), (width - edge, up * (height - edge), front),
                (width, up * height, side), (-width, up * height, side));
            AddFlat(SurfaceMaterial.Black, new Vector3(0, up, 0),
                (-width, up * height, side), (width, up * height, side),
                (width, up * height, Bottom), (-width, up * height, Bottom));
            AddFlat(SurfaceMaterial.Black, new Vector3(up, 0, 0),
                (up * width, height, side), (up * width, -height, side),
                (up * width, -height, Bottom), (up * width, height, Bottom));

            for (var i = 0; i < 12; i++)
            {
                const float step = 0.05f, half = 0.0125f, above = TongueHeight + 0.002f;
                var x = (i - 5.5f) * step;
                AddFlat(SurfaceMaterial.Gold, new Vector3(0, up, 0),
                    (x - half, up * above, 0.1f), (x + half, up * above, 0.1f),
                    (x + half, up * above, 0.4f), (x - half, up * above, 0.4f));
            }
        }
    }

    private void AddFlat(SurfaceMaterial stuff, Vector3 normal, params (float Across, float Up, float Deep)[] corners)
    {
        var way = ToLocal(normal);
        AddQuad(stuff, [.. corners.Select(c => Place(c.Across, c.Up, c.Deep))], [way, way, way, way]);
    }

    private void AddQuad(SurfaceMaterial stuff, Vector3[] corners, Vector3[] normals)
    {
        var first = _position.Count;
        _position.AddRange(corners);
        _normal.AddRange(normals);
        _uv.AddRange(Enumerable.Repeat(new Vector2((int)stuff, 0), 4));
        _index.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
    }

    private GltfPiece Mesh()
    {
        var tangent = _normal.Select(n =>
        {
            var along = MathF.Abs(n.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY;
            return new Vector4(Vector3.Normalize(along - n * Vector3.Dot(along, n)), 1);
        });
        return new GltfPiece("Socket", "", [.. _position], [.. _normal], [.. tangent], [.. _uv], [.. _index]);
    }
}
