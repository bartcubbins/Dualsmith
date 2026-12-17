// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Dualsmith.Pad3D;

/// <summary>Values are stored in Pad.bin and used in Pad.hlsl, except for the hat, see <see cref="PadHat"/>.</summary>
public enum PadPart
{
    Body, Stick, Cross, Circle, Square, Triangle, DPad, Create, Options, PS, Mute, Bumper, Trigger, Touchpad, Light,
    Well, Socket, Hat,
}

/// <summary>
/// Vertex layout of the model file: position, normal + ambient occlusion, tangent + handedness (16 bit), texture
/// coordinates.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct PadVertex(Vector3 position, ulong normal, ulong tangent, Vector2 uv)
{
    public readonly Vector3 Position = position;
    public readonly ulong Normal = normal, Tangent = tangent;
    public readonly Vector2 Uv = uv;
}

/// <param name="Side">-1 = left, 1 = right. D-pad: 0 = up, 1 = right, 2 = down, 3 = left.</param>
/// <param name="Alpha">Less than 1 for transparent pieces.</param>
/// <param name="Axis">Direction the button faces.</param>
/// <param name="Min">Bounding box of the whole button.</param>
public sealed record PadPiece(
    PadPart Part,
    int Side,
    int Material,
    float Alpha,
    Vector3 Axis,
    Vector3 Min,
    Vector3 Max,
    PadVertex[] Vertices,
    uint[] Indices);

/// <summary>Block-compressed textures with all mip levels: colour (BC1), normals (BC5), roughness (BC4).</summary>
public sealed record PadMaterial(byte[] Color, byte[] Normal, byte[] Roughness);

/// <summary>
/// The 3D model. Units are centimetres: x right, y towards the triggers, z out of the face. Pad.bin is generated from
/// design/model by tools/PadModelBuilder.
/// </summary>
public sealed class PadModel
{
    public PadPiece[] Pieces { get; }
    public PadMaterial[] Materials { get; }
    public int TextureSize { get; }

    /// <summary>
    /// Unpacks the model, which takes tens of megabytes. Not cached, since the renderer uploads it to the graphics
    /// card.
    /// </summary>
    public PadModel()
    {
        using var file = typeof(PadModel).Assembly.GetManifestResourceStream("Pad.bin")!;
        using var r = new BinaryReader(new BufferedStream(new BrotliStream(file, CompressionMode.Decompress), 1 << 16));

        Vector3 Vector() => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        T[] Array<T>(int count) where T : unmanaged
        {
            var a = new T[count];
            r.BaseStream.ReadExactly(MemoryMarshal.AsBytes(a.AsSpan()));
            return a;
        }

        Pieces = new PadPiece[r.ReadInt32()];
        for (var i = 0; i < Pieces.Length; i++)
        {
            var part = (PadPart)r.ReadByte();
            var side = r.ReadSByte();
            var material = r.ReadByte();
            var alpha = r.ReadSingle();
            var axis = Vector();
            var min = Vector();
            var max = Vector();
            var vertices = r.ReadInt32();
            var indices = r.ReadInt32();
            Pieces[i] = new PadPiece(
                part, side, material, alpha, axis, min, max, Array<PadVertex>(vertices), Array<uint>(indices));
        }

        TextureSize = r.ReadInt32();
        Materials = new PadMaterial[r.ReadInt32()];
        // Blocks per level, down to 4 x 4 pixels.
        var blocks = 0;

        for (var n = TextureSize; n >= 4; n /= 2)
        {
            blocks += n / 4 * (n / 4);
        }

        for (var i = 0; i < Materials.Length; i++)
        {
            Materials[i] = new PadMaterial(Array<byte>(blocks * 8), Array<byte>(blocks * 16), Array<byte>(blocks * 8));
        }
    }

    /// <summary>Text on the back, 0..255 per pixel.</summary>
    public static (int Width, int Height, byte[] Pixels) Label()
    {
        using var file = typeof(PadModel).Assembly.GetManifestResourceStream("Label.bin")!;
        using var r = new BinaryReader(new BrotliStream(file, CompressionMode.Decompress));
        var width = r.ReadInt32();
        var height = r.ReadInt32();
        var pixels = new byte[width * height];

        r.BaseStream.ReadExactly(pixels);
        return (width, height, pixels);
    }

    /// <summary>Position on the touchpad for a finger at 0..1.</summary>
    public static Vector2 TouchpadPoint(float x, float y)
    {
        var py = 4.75f - 2.95f * y;
        return new Vector2((x * 2 - 1) * (2.75f + (py - 1.7f) * 0.13f), py);
    }
}
