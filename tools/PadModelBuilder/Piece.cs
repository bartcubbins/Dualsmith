// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;

/// <summary>A mesh in the format of the app: in centimetres and with numeric ids instead of names.</summary>
sealed record Piece(int Part, int Side, int Material, float Alpha, GltfPiece Mesh)
{
    /// <summary>In file order. Textures are named "shell-color.png" and so on.</summary>
    public static readonly string[] Materials = ["controls", "shell", "touchpad"];

    // The clear caps of the buttons, which have the normal map of "controls".
    private const string Clear = "clear";

    // The order must match PadPart in the app.
    private static readonly string[] Parts =
    [
        "Body", "Stick", "Cross", "Circle", "Square", "Triangle", "DPad", "Create", "Options", "PS", "Mute", "Bumper",
        "Trigger", "Touchpad", "Light", "Well", "Socket",
    ];

    public string PartName => Parts[Part];

    public bool IsClear => Alpha < 1;

    /// <summary>A button that moves straight down, from cross to Mute.</summary>
    public bool IsButton => Part >= PartOf("Cross") && Part <= PartOf("Mute");

    public IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> Triangles =>
        Mesh.Index.Chunk(3).Select(t => (Mesh.Position[t[0]], Mesh.Position[t[1]], Mesh.Position[t[2]]));

    public static List<Piece> LoadAll(string gltf) => [.. Gltf.Load(gltf).Select(From)];

    /// <summary>Creates a piece that is not part of the source file.</summary>
    public static Piece Create(string part, int material, GltfPiece mesh) => new(PartOf(part), 0, material, 1, mesh);

    // The name consists of the part and usually a side, for example "Stick.L".
    private static Piece From(GltfPiece piece)
    {
        var name = piece.Name.Split('.');
        var isClear = piece.Material == Clear;

        var material = Array.IndexOf(Materials, isClear ? "controls" : piece.Material);
        if (material < 0)
        {
            throw new ArgumentException($"There is no material called {piece.Material}");
        }

        // Metres to centimetres.
        var mesh = piece with { Position = [.. piece.Position.Select(v => v * 100)] };
        return new Piece(
            PartOf(name[0]), GetSide(name.Length > 1 ? name[1] : ""), material, isClear ? 0.2f : 1, mesh);
    }

    private static int PartOf(string name)
    {
        var part = Array.IndexOf(Parts, name);
        return part >= 0 ? part : throw new ArgumentException($"There is no part called {name}");
    }

    private static int GetSide(string name) => name switch
    {
        "" or "Up" => 0,
        "R" or "Right" => 1,
        "Down" => 2,
        "Left" => 3,
        "L" => -1,
        _ => throw new ArgumentException($"There is no side called {name}"),
    };
}
