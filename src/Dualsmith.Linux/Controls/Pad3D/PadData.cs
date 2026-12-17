// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Pad3D;

namespace Dualsmith.Controls.Pad3D;

/// <summary>Model data prepared for the GPU. Loading takes some time.</summary>
internal sealed class PadData
{
    // Sufficient for a window and a quarter of the memory.
    private const int MaxTexture = 1024;

    public sealed record Level(int Size, byte[] Pixels);
    public sealed record Material(Level[] Color, Level[] Normal, Level[] Roughness);

    public List<(PadPiece Piece, int Start, int Count)> Draws { get; } = [];
    public PadVertex[] Vertices { get; }
    public uint[] Indices { get; }
    public Material[] Materials { get; }

    /// <summary>Used for hit testing.</summary>
    public PadPiece[] Pieces { get; }

    public PadData(PadModel model)
    {
        var vertices = new List<PadVertex>();
        var indices = new List<uint>();

        // Transparent plastic is drawn last.
        foreach (var piece in model.Pieces.Append(PadHat.Create()).OrderBy(p => p.Alpha < 1))
        {
            Draws.Add((piece with { Vertices = [], Indices = [] }, indices.Count, piece.Indices.Length));
            var first = (uint)vertices.Count;
            vertices.AddRange(piece.Vertices);
            indices.AddRange(piece.Indices.Select(i => first + i));
        }

        Pieces = [.. Draws.Select(d => d.Piece)];
        Vertices = [.. vertices];
        Indices = [.. indices];

        // Bytes per block (BC4/BC1 and BC5).
        const int small = 8, big = 16;
        var size = model.TextureSize;
        Materials =
        [
            .. model.Materials.AsParallel().AsOrdered().Select(m => new Material(
                Unpack(m.Color, size, small, Blocks.Color),
                Unpack(m.Normal, size, big, (d, n) => Blocks.Channels(d, n, 2)),
                Unpack(m.Roughness, size, small, (d, n) => Blocks.Channels(d, n, 1))))
        ];
    }

    private delegate byte[] Unpacker(ReadOnlySpan<byte> data, int size);

    private static Level[] Unpack(byte[] data, int size, int blockSize, Unpacker unpack)
    {
        var levels = new List<Level>();
        var offset = 0;

        for (var n = size; n >= 4; n /= 2)
        {
            var length = n / 4 * (n / 4) * blockSize;
            if (n <= MaxTexture)
            {
                levels.Add(new Level(n, unpack(data.AsSpan(offset, length), n)));
            }

            offset += length;
        }

        return [.. levels];
    }
}
