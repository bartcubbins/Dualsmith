// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.IO.Compression;
using System.Numerics;

// Converts the model of the controller (design/model) to Pad.bin, which is embedded in the app:
//   dotnet run -c Release --project tools/PadModelBuilder -- <dualsense.gltf> <Pad.bin> [fast]
// "fast" skips the slow compression for quick tests. PadModel.cs reads the file.
const int textureSize = 2048;

var model = args[0];
var target = args[1];
var level = args.Contains("fast") ? CompressionLevel.Fastest : CompressionLevel.SmallestSize;

var pieces = Piece.LoadAll(model);
Socket.Replace(pieces);
ClearButtons.MakeSolid(pieces);
var sky = new AmbientOcclusion(pieces);
using var unpacked = new MemoryStream();
var file = new ModelFile(unpacked);

file.Write(pieces.Count);
foreach (var button in pieces.GroupBy(p => (p.Part, p.Side)))
{
    file.WriteButton([.. button], sky);
}

file.Write(textureSize);
file.Write(Piece.Materials.Length);
foreach (var material in Piece.Materials)
{
    file.Write(PackMaterial(material));
}

using (var stream = File.Create(target))
using (var packed = new BrotliStream(stream, level))
{
    unpacked.WriteTo(packed);
}

Console.WriteLine($"{unpacked.Length / 1e6:0.0} MB -> {new FileInfo(target).Length / 1e6:0.0} MB");

// Colour, normals and roughness.
byte[] PackMaterial(string material)
{
    var color = Read("color");
    if (material == "shell")
    {
        RemovePrint(color);
    }

    // glTF stores roughness in the green channel, while BC4 compresses the first one.
    var roughness = Read("roughness").Select(c => new Vector3(c.Y)).ToArray();
    return
    [
        .. Textures.Pack(color, textureSize, 8, Textures.Bc1),
        .. Textures.Pack(Read("normal"), textureSize, 16, Textures.Bc5),
        .. Textures.Pack(roughness, textureSize, 8, Textures.Bc4),
    ];

    Vector3[] Read(string kind)
    {
        var folder = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(model))!, "textures");
        return Textures.Read(Path.Combine(folder, $"{material}-{kind}.png"), textureSize);
    }
}

// The label is drawn by the app, see PadModel.Label, because it would be blurred at this texture size.
static void RemovePrint(Vector3[] shell)
{
    // This area is otherwise empty and has a uniform colour.
    const int left = (int)(0.18f * textureSize), right = (int)(0.32f * textureSize);
    const int top = (int)(0.38f * textureSize), bottom = (int)(0.625f * textureSize);
    var plain = shell[top * textureSize + left];

    for (var y = top; y < bottom; y++)
    {
        Array.Fill(shell, plain, y * textureSize + left, right - left);
    }
}
