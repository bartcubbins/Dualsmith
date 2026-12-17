// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;

namespace Dualsmith.Pad3D;

/// <summary>
/// Santa hat on the touchpad, shown during the season of <see cref="Snow"/>. The mesh is generated here and not part of
/// the model file. Its texture coordinates carry extra data: U separates fur from cloth, V is how much a vertex may
/// swing.
/// </summary>
public static class PadHat
{
    private const float Cloth = 0, Fur = 1;
    private const float Size = 0.84f;
    // Radii in centimetres.
    private const float Brim = 1.12f, BrimFur = 0.3f, Pompom = 0.36f;

    // The centre of the brim on the controller, and the tilt of the hat.
    private static readonly Vector3 Place = new(2.2f, 5.05f, 1.05f);

    private static readonly Quaternion Lean =
        Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -0.3f) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.12f);

    // The centre line of the cone, which folds over to the side.
    private static readonly Vector3[] Way =
        [default, new(0, 1.9f, 0), new(1.05f, 2.55f, 0.1f), new(2.05f, 0.85f, 0.35f)];

    /// <summary>Position of the pompom.</summary>
    internal static Vector3 Tip { get; } = Place + Size * Vector3.Transform(Middle(1), Lean);

    public static PadPiece Create()
    {
        var mesh = new Mesh();
        mesh.Add(104, 92, Cone, Cloth, along => along * along, Open);
        mesh.Add(72, 20, FurRing, Fur, _ => 0, (_, _) => UnderFur);
        mesh.Add(32, 20, FurBall, Fur, _ => 1, (_, _) => UnderFur);
        mesh.AddHairs(6000, FurRing, 0, 0.19f);
        mesh.AddHairs(1800, FurBall, 1, 0.2f);

        var points = mesh.Vertices.Select(v => v.Position).ToArray();
        return new PadPiece(
            PadPart.Hat, 0, 0, 1, Vector3.UnitY, points.Aggregate(Vector3.Min), points.Aggregate(Vector3.Max),
            [.. mesh.Vertices], [.. mesh.Indices]);
    }

    /// <summary>Scales the hat up from where it sits.</summary>
    internal static Matrix4x4 GetGrowth(float part) =>
        Matrix4x4.CreateTranslation(-Place) * Matrix4x4.CreateScale(part) * Matrix4x4.CreateTranslation(Place);

    // around: 0..1 around the cone.
    // along: 0..1 from the brim to the tip.
    private static Vector3 Cone(float around, float along)
    {
        var angle = around * MathF.Tau;
        var ahead = Vector3.Normalize(Middle(along + 0.01f) - Middle(along - 0.01f));
        var side = Vector3.Normalize(Vector3.Cross(ahead, Vector3.UnitZ));
        var front = Vector3.Cross(side, ahead);

        // Slightly irregular, and flatter above the brim, where nothing holds the cloth open.
        var lumps = 1 + 0.12f * Noise(angle, along * 5, 1) * Math.Min(along * 5, 1);
        var radius = (Brim * MathF.Pow(1 - along, 0.9f) + 0.1f) * lumps * (1 - 0.26f * Crease(around, along));
        var flat = 1 - 0.3f * Math.Clamp((along - 0.15f) / 0.4f, 0, 1);

        return Middle(along) + (side * MathF.Cos(angle) + front * (MathF.Sin(angle) * flat)) * radius;
    }

    // The depth of the creases, 0..1. The cloth is compressed at the bend, mostly on the inside, and gathered above the
    // brim.
    private static float Crease(float around, float along)
    {
        var angle = around * MathF.Tau;
        var bend = MathF.Exp(-MathF.Pow((along - 0.5f) / 0.27f, 2));
        var inside = 0.75f + 0.25f * MathF.Cos(angle);
        var across = Valley(along * 7 + 1.1f * Noise(angle, along * 3, 2) + 0.35f * MathF.Sin(angle));
        var gathered = Valley(around * 8 + 0.9f * Noise(angle, along * 3, 3));
        var patchy = 0.75f + 0.25f * Noise(angle, along * 6, 4);

        return Math.Clamp(
            (across * bend * inside + gathered * 1.1f * MathF.Exp(-along * 2.6f)) * patchy, 0, 1);
    }

    // Narrow valleys with wide round hills in between, one per whole number.
    private static float Valley(float x) => MathF.Pow(1 - MathF.Abs(MathF.Sin(x * MathF.PI)), 1.8f);

    // Ambient occlusion: darker in the creases and below the fur.
    private static float Open(float around, float along) =>
        (1 - 0.6f * Crease(around, along)) * (0.5f + 0.5f * Math.Clamp((Middle(along).Y - BrimFur) / 0.5f, 0, 1));

    // Smooth noise around the cone, -1..1. kind selects the pattern.
    private static float Noise(float angle, float along, int kind)
    {
        var p = new Vector3(1.3f * MathF.Cos(angle), 1.3f * MathF.Sin(angle), along) + new Vector3(kind * 17.3f);
        var cell = new Vector3(MathF.Floor(p.X), MathF.Floor(p.Y), MathF.Floor(p.Z));
        var way = p - cell;
        way = way * way * (new Vector3(3) - 2 * way);

        var sum = 0f;
        for (var i = 0; i < 8; i++)
        {
            var corner = new Vector3(i & 1, i >> 1 & 1, i >> 2);
            var near = Vector3.One - Vector3.Abs(corner - way);
            sum += near.X * near.Y * near.Z * Number(cell + corner);
        }

        return sum;

        // Deterministic noise, -1..1.
        static float Number(Vector3 at)
        {
            var mixed = (uint)((int)at.X * 73856093 ^ (int)at.Y * 19349663 ^ (int)at.Z * 83492791);
            mixed = (mixed ^ mixed >> 15) * 2246822519;
            mixed = (mixed ^ mixed >> 13) * 3266489917;
            return (mixed >> 16) / 32767.5f - 1;
        }
    }

    private static Vector3 Middle(float t)
    {
        var left = 1 - t;
        return 3 * left * left * t * Way[1] + 3 * left * t * t * Way[2] + t * t * t * Way[3];
    }

    private static Vector3 FurRing(float around, float across)
    {
        // The seam is on the inside.
        var (angle, turn) = (around * MathF.Tau, (across + 0.5f) * MathF.Tau);
        var thick = BrimFur * Tufts(around * 44, across * 9);
        var radius = Brim + 0.02f + thick * MathF.Cos(turn);
        return new Vector3(radius * MathF.Cos(angle), thick * MathF.Sin(turn), radius * MathF.Sin(angle));
    }

    private static Vector3 FurBall(float around, float up)
    {
        var (angle, turn) = (around * MathF.Tau, (up - 0.5f) * MathF.PI);
        var radius = Pompom * Tufts(around * 16, up * 9);
        var way = new Vector3(MathF.Cos(turn) * MathF.Cos(angle), MathF.Sin(turn), MathF.Cos(turn) * MathF.Sin(angle));
        return Middle(1) + way * radius;
    }

    // The variation of the fur thickness, around 1.
    private static float Tufts(float x, float y) =>
        1 + 0.05f * MathF.Sin(x * MathF.Tau / 4) * MathF.Sin(y * MathF.Tau / 3)
        + 0.03f * MathF.Sin(x * MathF.Tau / 2 + y * 2.1f);

    // Brightness between the hairs.
    private const float UnderFur = 0.72f;

    private sealed class Mesh
    {
        // Fixed seed, so that the hat always looks the same.
        private readonly Random _random = new(24);

        public List<PadVertex> Vertices { get; } = [];
        public List<uint> Indices { get; } = [];

        /// <summary>Adds a grid that is rolled up into a round shape.</summary>
        /// <param name="shape">Position of a surface point, both coordinates 0..1.</param>
        /// <param name="loose">How much a point swings, by its position along the surface.</param>
        /// <param name="open">Ambient occlusion, 0..1.</param>
        public void Add(
            int across, int along, Func<float, float, Vector3> shape, float stuff, Func<float, float> loose,
            Func<float, float, float> open)
        {
            var first = (uint)Vertices.Count;
            var places = new Vector3[across, along + 1];
            for (var j = 0; j <= along; j++)
            {
                for (var i = 0; i < across; i++)
                {
                    places[i, j] = shape(i / (float)across, j / (float)along);
                }
            }

            for (var j = 0; j <= along; j++)
            {
                for (var i = 0; i <= across; i++)
                {
                    var here = i % across;
                    // All points at the poles are identical.
                    var row = Math.Clamp(j, 1, along - 1);
                    var right = places[(here + 1) % across, row] - places[(here + across - 1) % across, row];
                    var up = places[here, row + 1] - places[here, row - 1];
                    var (x, y) = (i / (float)across, j / (float)along);
                    Add(places[here, j], Vector3.Cross(up, right), right, open(x, y), new Vector2(stuff, loose(y)));
                }
            }

            // Index offset to the next row.
            var next = (uint)across + 1;
            for (var j = 0u; j < along; j++)
            {
                for (var i = 0u; i < across; i++)
                {
                    var corner = first + j * next + i;
                    Indices.AddRange(
                        [corner, corner + 1, corner + next, corner + 1, corner + next + 1, corner + next]);
                }
            }
        }

        /// <summary>Adds fur: thin triangles that lean in random directions.</summary>
        /// <param name="length">Maximum length in centimetres.</param>
        public void AddHairs(int count, Func<float, float, Vector3> shape, float loose, float length)
        {
            // Half the width at the root.
            const float half = 0.013f;

            for (var i = 0; i < count; i++)
            {
                var (x, y) = (_random.NextSingle(), _random.NextSingle());
                var normal = Out(shape, x, y);
                var lean = new Vector3(Any(), Any() - 0.25f, Any()) * 0.8f;
                var way = Vector3.Normalize(normal + lean);
                var root = shape(x, y) - normal * 0.02f;
                var side = Vector3.Normalize(Vector3.Cross(way, new Vector3(Any(), Any(), Any() + 1.5f))) * half;
                var tip = root + way * length * (0.55f + 0.45f * _random.NextSingle());

                // Lighter tips give the fur depth.
                var soft = Vector3.Normalize(normal + 0.5f * lean);
                var about = new Vector2(Fur, loose);
                Indices.AddRange([(uint)Vertices.Count, (uint)Vertices.Count + 1, (uint)Vertices.Count + 2]);
                Add(root - side, soft, side, UnderFur, about);
                Add(root + side, soft, side, UnderFur, about);
                Add(tip, soft, side, 1, about);
            }

            float Any() => _random.NextSingle() * 2 - 1;
        }

        private void Add(Vector3 place, Vector3 normal, Vector3 tangent, float open, Vector2 about) =>
            Vertices.Add(new PadVertex(
                Place + Size * Vector3.Transform(place, Lean),
                Packed(Vector3.Normalize(Vector3.Transform(normal, Lean)), open),
                Packed(Vector3.Normalize(Vector3.Transform(tangent, Lean)), 1),
                about));

        // The surface normal at a point of the shape.
        private static Vector3 Out(Func<float, float, Vector3> shape, float x, float y)
        {
            const float step = 0.004f;
            y = Math.Clamp(y, step, 1 - step);
            var right = shape(x + step, y) - shape(x - step, y);
            return Vector3.Normalize(Vector3.Cross(shape(x, y + step) - shape(x, y - step), right));
        }

        // The packed format of PadVertex: four values of -1..1 with 16 bits each.
        private static ulong Packed(Vector3 v, float last)
        {
            static ulong Part(float x) => (ushort)(short)MathF.Round(Math.Clamp(x, -1, 1) * short.MaxValue);
            return Part(v.X) | Part(v.Y) << 16 | Part(v.Z) << 32 | Part(last) << 48;
        }
    }
}
