// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;

/// <param name="Name">Name of the node, which contains part and side, like "Stick.L".</param>
public sealed record GltfPiece(
    string Name, string Material, Vector3[] Position, Vector3[] Normal, Vector4[] Tangent, Vector2[] Uv, int[] Index);

/// <summary>
/// Reads glTF 2.0 with separate data files, as exported by Blender with "glTF Separate" and "Tangents".
/// </summary>
public sealed class Gltf
{
    // Component types of glTF.
    private const int Byte = 5121, Short = 5123, Float = 5126;

    private readonly JsonElement _root;
    private readonly byte[][] _buffers;
    private readonly List<GltfPiece> _pieces = [];

    private Gltf(JsonElement root, string folder)
    {
        _root = root;
        _buffers =
        [
            .. root.GetProperty("buffers").EnumerateArray()
                .Select(b => Uri.UnescapeDataString(b.GetProperty("uri").GetString()!))
                .Select(name => File.ReadAllBytes(Path.Combine(folder, name))),
        ];
    }

    public static List<GltfPiece> Load(string path)
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(path));
        var root = json.RootElement;
        var file = new Gltf(root, Path.GetDirectoryName(Path.GetFullPath(path))!);

        var scene = root.GetProperty("scenes")[Number(root, "scene")];
        file.AddNodes(scene.GetProperty("nodes"), Matrix4x4.Identity);
        return file._pieces;
    }

    // Numbers: indexes of the nodes.
    private void AddNodes(JsonElement numbers, Matrix4x4 parent)
    {
        foreach (var number in numbers.EnumerateArray())
        {
            var node = _root.GetProperty("nodes")[number.GetInt32()];
            var world = Place(node) * parent;

            if (node.TryGetProperty("mesh", out var mesh))
            {
                AddMesh(node.GetProperty("name").GetString()!, mesh.GetInt32(), world);
            }

            if (node.TryGetProperty("children", out var children))
            {
                AddNodes(children, world);
            }
        }
    }

    // A mesh has one primitive per material.
    private void AddMesh(string name, int mesh, Matrix4x4 world)
    {
        Matrix4x4.Invert(world, out var back);
        // Inverse transpose, which keeps normals correct with non-uniform scaling.
        var turn = Matrix4x4.Transpose(back);

        foreach (var part in _root.GetProperty("meshes")[mesh].GetProperty("primitives").EnumerateArray())
        {
            var data = part.GetProperty("attributes");
            if (!data.TryGetProperty("TANGENT", out var tangents))
            {
                throw new InvalidDataException($"{name} has no tangents, they are an option of the export");
            }

            var material = _root.GetProperty("materials")[part.GetProperty("material").GetInt32()];
            _pieces.Add(new GltfPiece(
                name,
                material.GetProperty("name").GetString()!,
                [.. Floats<Vector3>(data.GetProperty("POSITION")).Select(v => Vector3.Transform(v, world))],
                [.. Floats<Vector3>(data.GetProperty("NORMAL")).Select(v => Turn(v, turn))],
                [.. Floats<Vector4>(tangents).Select(v => new Vector4(Turn(v.AsVector3(), world), v.W))],
                Floats<Vector2>(data.GetProperty("TEXCOORD_0")),
                Indices(part.GetProperty("indices"))));
        }
    }

    private static Vector3 Turn(Vector3 v, Matrix4x4 turn) => Vector3.Normalize(Vector3.TransformNormal(v, turn));

    private T[] Floats<T>(JsonElement number) where T : unmanaged
    {
        var list = _root.GetProperty("accessors")[number.GetInt32()];
        return list.GetProperty("componentType").GetInt32() == Float
            ? Elements<T>(list)
            : throw new NotSupportedException("only numbers of the type float");
    }

    private int[] Indices(JsonElement number)
    {
        var list = _root.GetProperty("accessors")[number.GetInt32()];
        return list.GetProperty("componentType").GetInt32() switch
        {
            Byte => [.. Elements<byte>(list)],
            Short => [.. Elements<ushort>(list)],
            _ => [.. Elements<uint>(list).Select(i => (int)i)],
        };
    }

    // List: the accessor that describes the location and type of the data.
    private T[] Elements<T>(JsonElement list) where T : unmanaged
    {
        var view = _root.GetProperty("bufferViews")[list.GetProperty("bufferView").GetInt32()];
        var start = Number(view, "byteOffset") + Number(list, "byteOffset");
        var data = _buffers[view.GetProperty("buffer").GetInt32()].AsSpan(start);
        var size = Marshal.SizeOf<T>();
        var step = Number(view, "byteStride", size);

        var all = new T[list.GetProperty("count").GetInt32()];
        for (var i = 0; i < all.Length; i++)
        {
            all[i] = MemoryMarshal.Read<T>(data.Slice(i * step, size));
        }

        return all;
    }

    private static int Number(JsonElement from, string name, int missing = 0) =>
        from.TryGetProperty(name, out var value) ? value.GetInt32() : missing;

    // The local transform of a node, either as a matrix or as separate scale, rotation and translation.
    private static Matrix4x4 Place(JsonElement node)
    {
        float[]? Values(string name) =>
            node.TryGetProperty(name, out var v) ? [.. v.EnumerateArray().Select(x => x.GetSingle())] : null;

        if (Values("matrix") is { } m)
        {
            return MemoryMarshal.Read<Matrix4x4>(MemoryMarshal.AsBytes(m.AsSpan()));
        }

        var place = Matrix4x4.Identity;
        if (Values("scale") is { } s)
        {
            place *= Matrix4x4.CreateScale(s[0], s[1], s[2]);
        }

        if (Values("rotation") is { } r)
        {
            place *= Matrix4x4.CreateFromQuaternion(new Quaternion(r[0], r[1], r[2], r[3]));
        }

        if (Values("translation") is { } t)
        {
            place *= Matrix4x4.CreateTranslation(t[0], t[1], t[2]);
        }

        return place;
    }
}
