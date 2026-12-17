// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;

/// <summary>Bounding volume hierarchy for ray casting.</summary>
public sealed class RayTree
{
    // The maximum number of triangles in a leaf.
    private const int Few = 6;

    // Left: index of the first child, followed by the second one. -1 for a leaf.
    // Start: first triangle of a leaf.
    private readonly record struct Node(Vector3 Min, Vector3 Max, int Left, int Start, int Count);

    // A vertex and its two edges.
    private readonly (Vector3 Corner, Vector3 Edge1, Vector3 Edge2)[] _triangles;
    private readonly List<Node> _nodes = [];

    public RayTree((Vector3 A, Vector3 B, Vector3 C)[] triangles)
    {
        _nodes.Add(default);
        Build(0, triangles, 0, triangles.Length);
        _triangles = [.. triangles.Select(t => (t.A, t.B - t.A, t.C - t.A))];
    }

    // Builds the node for a range of triangles, which are sorted in place.
    private void Build(int node, (Vector3 A, Vector3 B, Vector3 C)[] all, int start, int count)
    {
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);

        foreach (var (a, b, c) in all.AsSpan(start, count))
        {
            min = Vector3.Min(min, Vector3.Min(a, Vector3.Min(b, c)));
            max = Vector3.Max(max, Vector3.Max(a, Vector3.Max(b, c)));
        }

        if (count <= Few)
        {
            _nodes[node] = new Node(min, max, -1, start, count);
            return;
        }

        // Split at the median along the longest axis.
        var size = max - min;
        var axis = size.X > size.Y && size.X > size.Z ? 0
            : size.Y > size.Z ? 1
            : 2;
        var byMiddle = Comparer<(Vector3 A, Vector3 B, Vector3 C)>.Create((x, y) =>
            (x.A[axis] + x.B[axis] + x.C[axis]).CompareTo(y.A[axis] + y.B[axis] + y.C[axis]));
        Array.Sort(all, start, count, byMiddle);

        var left = _nodes.Count;
        _nodes.Add(default);
        _nodes.Add(default);
        _nodes[node] = new Node(min, max, left, 0, 0);
        Build(left, all, start, count / 2);
        Build(left + 1, all, start + count / 2, count - count / 2);
    }

    /// <summary>Distance to the nearest hit, or <paramref name="far"/>.</summary>
    public float Cast(Vector3 from, Vector3 way, float far)
    {
        Span<int> waiting = stackalloc int[64];
        var count = 1;
        waiting[0] = 0;
        var inverse = Vector3.One / way;

        while (count > 0)
        {
            var node = _nodes[waiting[--count]];
            if (MissesBox(node, from, inverse, far)) continue;

            if (node.Left >= 0)
            {
                waiting[count++] = node.Left;
                waiting[count++] = node.Left + 1;
                continue;
            }

            for (var i = node.Start; i < node.Start + node.Count; i++)
            {
                far = Hit(_triangles[i], from, way, far);
            }
        }

        return far;
    }

    private static bool MissesBox(in Node box, Vector3 from, Vector3 inverse, float far)
    {
        var a = (box.Min - from) * inverse;
        var b = (box.Max - from) * inverse;
        var near = Vector3.Min(a, b);
        var away = Vector3.Max(a, b);
        var enters = MathF.Max(near.X, MathF.Max(near.Y, near.Z));
        var leaves = MathF.Min(away.X, MathF.Min(away.Y, away.Z));

        return enters > MathF.Min(far, leaves) || leaves < 0;
    }

    // The Möller-Trumbore intersection test. Returns the distance, or far if the triangle is missed or something is
    // closer.
    private static float Hit(
        in (Vector3 Corner, Vector3 Edge1, Vector3 Edge2) triangle, Vector3 from, Vector3 way, float far)
    {
        var p = Vector3.Cross(way, triangle.Edge2);
        var scale = Vector3.Dot(triangle.Edge1, p);
        // Parallel to the triangle.
        if (MathF.Abs(scale) < 1e-9f) return far;

        // Barycentric coordinates.
        var offset = from - triangle.Corner;
        var u = Vector3.Dot(offset, p) / scale;
        if (u < 0 || u > 1) return far;

        var q = Vector3.Cross(offset, triangle.Edge1);
        var v = Vector3.Dot(way, q) / scale;
        if (v < 0 || u + v > 1) return far;

        var distance = Vector3.Dot(triangle.Edge2, q) / scale;
        return distance > 0 && distance < far ? distance : far;
    }
}
