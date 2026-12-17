// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;

/// <summary>Writes Pad.bin before compression. PadModel.cs reads the fields in the same order.</summary>
sealed class ModelFile(Stream stream)
{
    private readonly BinaryWriter _file = new(stream);

    public void Write(int value) => _file.Write(value);

    public void Write(byte[] bytes) => _file.Write(bytes);

    /// <param name="button">All pieces that move together. They share an axis and a bounding box.</param>
    public void WriteButton(Piece[] button, AmbientOcclusion sky)
    {
        var axis = button[0].IsButton ? Facing(button) : Vector3.UnitZ;
        var points = button.SelectMany(p => p.Mesh.Position).ToArray();
        var min = points.Aggregate(Vector3.Min);
        var max = points.Aggregate(Vector3.Max);
        Console.WriteLine(
            $"{button[0].PartName,-9} {button[0].Side,2}  {min:0.00} .. {max:0.00}  axis {axis:0.00}");

        foreach (var piece in button)
        {
            _file.Write((byte)piece.Part);
            _file.Write((sbyte)piece.Side);
            _file.Write((byte)piece.Material);
            _file.Write(piece.Alpha);
            Write(axis);
            Write(min);
            Write(max);
            WriteMesh(piece.Mesh, sky);
        }
    }

    // The direction in which a button faces: the sum of its triangle normals without the sides.
    private static Vector3 Facing(Piece[] button)
    {
        var sum = Vector3.Zero;
        foreach (var (a, b, c) in button.SelectMany(p => p.Triangles))
        {
            // Its length is proportional to the area of the triangle.
            var normal = Vector3.Cross(b - a, c - a);
            if (Vector3.Normalize(normal).Z > 0.6f)
            {
                sum += normal;
            }
        }

        return Vector3.Normalize(sum);
    }

    private void WriteMesh(GltfPiece mesh, AmbientOcclusion sky)
    {
        var count = mesh.Position.Length;
        var open = new float[count];
        Parallel.For(0, count, i => open[i] = sky.At(mesh.Position[i], mesh.Normal[i]));

        _file.Write(count);
        _file.Write(mesh.Index.Length);

        for (var i = 0; i < count; i++)
        {
            Write(mesh.Position[i]);
            WriteShorts(mesh.Normal[i], open[i]);
            WriteShorts(mesh.Tangent[i].AsVector3(), mesh.Tangent[i].W);
            _file.Write(mesh.Uv[i].X);
            _file.Write(mesh.Uv[i].Y);
        }

        foreach (var i in mesh.Index)
        {
            _file.Write(i);
        }
    }

    private void Write(Vector3 v)
    {
        _file.Write(v.X);
        _file.Write(v.Y);
        _file.Write(v.Z);
    }

    // Four values of -1..1 with 16 bits each.
    private void WriteShorts(Vector3 v, float last)
    {
        foreach (var number in (ReadOnlySpan<float>)[v.X, v.Y, v.Z, last])
        {
            _file.Write((short)MathF.Round(Math.Clamp(number, -1, 1) * 32767));
        }
    }
}
