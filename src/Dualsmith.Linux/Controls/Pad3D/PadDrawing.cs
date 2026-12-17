// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using System.Runtime.InteropServices;
using Dualsmith.Pad3D;

namespace Dualsmith.Controls.Pad3D;

/// <summary>Draws the controller with OpenGL. All calls must come from the thread that owns the context.</summary>
internal sealed class PadDrawing : IDisposable
{
    // Size of PadVertex.
    private const int Stride = 36;
    private const int WantedSamples = 4;
    private const int LabelSlot = 3;

    private readonly Gl _gl;
    private readonly List<(PadPiece Piece, int Start, int Count)> _draws;
    private readonly int _program, _glow, _veil, _sparks, _array, _empty, _vertices, _indices, _label;
    private readonly List<int[]> _materials = [];
    // Compiled when first needed, as that takes a moment.
    private int? _hammer;
    private readonly Dictionary<(int, string), int> _places = [];
    private readonly int _samples;
    private (int Frame, int Color, int Depth) _frame;
    private (int Width, int Height) _size;

    public PadDrawing(Gl gl, PadData data)
    {
        _gl = gl;
        _draws = data.Draws;
        _samples = Math.Min(WantedSamples, gl.Integer(Gl.MaxSamples));
        _program = gl.NewProgram("Pad");
        _glow = gl.NewProgram("Glow");
        _veil = gl.NewProgram("Veil");
        _sparks = gl.NewProgram("Sparks");
        _empty = gl.NewVertexArray();
        _array = gl.NewVertexArray();
        gl.BindVertexArray(_array);
        _vertices = gl.NewBuffer(Gl.ArrayBuffer, MemoryMarshal.AsBytes(data.Vertices.AsSpan()));
        _indices = gl.NewBuffer(Gl.ElementArrayBuffer, MemoryMarshal.AsBytes(data.Indices.AsSpan()));
        gl.Attribute(0, 3, Gl.Float, false, Stride, 0);
        gl.Attribute(1, 4, Gl.Short, true, Stride, 12);
        gl.Attribute(2, 4, Gl.Short, true, Stride, 20);
        gl.Attribute(3, 2, Gl.Float, false, Stride, 28);
        gl.BindVertexArray(0);

        gl.TightRows();
        foreach (var m in data.Materials)
        {
            _materials.Add(
            [
                Texture(m.Color, Gl.Srgb8Alpha8, Gl.Rgba),
                Texture(m.Normal, Gl.Rg8, Gl.Rg),
                Texture(m.Roughness, Gl.R8, Gl.Red)
            ]);
        }

        var (width, height, label) = PadModel.Label();
        _label = gl.NewTexture(Gl.ClampToEdge);
        gl.Picture(0, Gl.R8, width, height, Gl.Red, label);
        gl.GenerateMipmaps();

        gl.Use(_program);
        var slot = 0;

        foreach (var map in new[] { "ColorMap", "NormalMap", "RoughMap", "LabelMap" })
        {
            gl.Set(Place(_program, map), slot++);
        }

        if (gl.Error() is not 0 and var error)
        {
            throw new InvalidOperationException($"OpenGL {error:X4}");
        }
    }

    private int Texture(PadData.Level[] levels, int format, int layout)
    {
        var texture = _gl.NewTexture(Gl.Repeat);
        for (var i = 0; i < levels.Length; i++)
        {
            _gl.Picture(i, format, levels[i].Size, levels[i].Size, layout, levels[i].Pixels);
        }

        _gl.LastLevel(levels.Length - 1);
        return texture;
    }

    private int Place(int program, string name)
    {
        if (!_places.TryGetValue((program, name), out var place))
        {
            _places[(program, name)] = place = _gl.Place(program, name);
        }

        return place;
    }

    private void Set(int program, string name, Vector4 v) => _gl.Set(Place(program, name), v);
    private void Set(int program, string name, Matrix4x4 m) => _gl.Set(Place(program, name), m);

    /// <param name="target">Target framebuffer.</param>
    /// <param name="hasWall">Draw the background.</param>
    public void Draw(int target, int width, int height, PadPose pose, bool hasWall)
    {
        if (_size != (width, height))
        {
            // No-op if not created yet.
            _gl.DeleteFrame(_frame);
            _frame = _gl.NewFrame(_samples, width, height);
            _size = (width, height);
        }

        _gl.Disable(Gl.CullFace);
        _gl.Enable(Gl.Multisample);
        _gl.BindFrame(_frame.Frame);
        _gl.Viewport(width, height);
        // Transparent background.
        _gl.ClearColor(default);
        _gl.DepthMask(true);
        _gl.Clear(Gl.ColorBit);
        _gl.Enable(Gl.Blend);
        _gl.BlendFunc(Gl.One, Gl.OneMinusSrcAlpha);

        var aspect = width / (float)height;
        _gl.Disable(Gl.DepthTest);

        if (hasWall && pose.Behind != PadBehind.Nothing)
        {
            DrawWall(pose, aspect);
        }

        _gl.Enable(Gl.DepthTest);
        _gl.DepthFunc(Gl.Less);
        foreach (var layer in pose.GetLayers())
        {
            _gl.DepthMask(true);
            _gl.Clear(Gl.DepthBit);
            DrawPad(layer, aspect);
        }

        _gl.DepthMask(true);
        _gl.Disable(Gl.DepthTest);
        if (pose.Veil.W > 0)
        {
            DrawVeil(pose.Veil);
        }

        foreach (var burst in Sparks.Get(pose, width, height))
        {
            DrawSparks(burst, Sparks.GetColor(pose.IsOnDark));
        }

        if (Hammer.Get(pose, width, height) is { } hammer)
        {
            DrawHammer(hammer, width, height);
        }

        _gl.BindVertexArray(0);
        _gl.Use(0);
        _gl.BindTexture(0, 0);
        _gl.Resolve(_frame.Frame, target, width, height);
    }

    // The shadow is drawn on a wall behind the controller and follows its outline. The glow is part of the page, see
    // PageLight. Only the overlay preview draws it here.
    private void DrawWall(PadPose p, float aspect)
    {
        var (shadowAt, shadow, slots) = p.Wall(aspect);
        var light = p.Behind == PadBehind.ShadowAndLight ? PadPose.Linear(p.Lightbar) : default;
        var half = p.WallSize(aspect);

        _gl.Use(_glow);
        Set(_glow, "Wall", new Vector4(half, 0, 0));
        Set(_glow, "Shift", default(Vector4));
        Set(_glow, "ShadowAt", new Vector4(shadowAt, 0, 0));
        Set(_glow, "Shadow", shadow);
        Set(_glow, "Slots", slots);
        Set(_glow, "Lightbar", new Vector4(light, 1));
        _gl.BindVertexArray(_empty);
        _gl.DrawArrays(Gl.TriangleStrip, 4);
    }

    // Only covers the controller, see PadPose.Veil.
    private void DrawVeil(Vector4 veil)
    {
        _gl.BlendFunc(Gl.DstAlpha, Gl.OneMinusSrcAlpha);
        _gl.Use(_veil);
        Set(_veil, "Color", new Vector4(veil.AsVector3() * veil.W, veil.W));
        _gl.BindVertexArray(_empty);
        _gl.DrawArrays(Gl.TriangleStrip, 4);
        _gl.BlendFunc(Gl.One, Gl.OneMinusSrcAlpha);
    }

    // Sparks and the hammer are drawn on top of everything else.
    private void DrawSparks(Sparks.Burst burst, Vector4 color)
    {
        _gl.Use(_sparks);
        Set(_sparks, "About", burst.About);
        Set(_sparks, "Hit", burst.Hit);
        Set(_sparks, "Color", color);
        _gl.BindVertexArray(_empty);
        _gl.DrawArrays(Gl.Triangles, burst.Points);
    }

    private void DrawHammer(Hammer.Look look, int width, int height)
    {
        var program = _hammer ??= _gl.NewProgram("Hammer");
        _gl.Use(program);
        Set(program, "Size", new Vector4(width, height, 0, 0));
        Set(program, "Place", look.Place);
        Set(program, "Swing", look.Swing);
        Set(program, "Before", look.Before);
        _gl.BindVertexArray(_empty);
        _gl.DrawArrays(Gl.TriangleStrip, 4);
    }

    private void DrawPad(PadPose p, float aspect)
    {
        var (eye, viewProj) = p.Camera(aspect);
        var body = p.Body;
        var k = _program;

        _gl.Use(k);
        Set(k, "ViewProj", viewProj);

        foreach (var (name, value) in p.Values(eye))
        {
            Set(k, name, value);
        }

        _gl.BindVertexArray(_array);
        _gl.BindTexture(LabelSlot, _label);

        var material = -1;
        var accent = PadPose.Linear(p.Accent);

        foreach (var (piece, start, count) in _draws)
        {
            if (!p.Has(piece)) continue;

            _gl.DepthMask(piece.Alpha >= 1);
            if (piece.Material != material)
            {
                material = piece.Material;
                for (var i = 0; i < _materials[material].Length; i++)
                {
                    _gl.BindTexture(i, _materials[material][i]);
                }
            }

            var (move, pressed) = p.Animate(piece);
            Set(k, "World", move * body);
            Set(k, "Sway", p.GetSway(piece));
            Set(k, "Accent", new Vector4(accent, pressed));
            Set(k, "Button", new Vector4((piece.Min + piece.Max) / 2, 0) { W = (piece.Max.X - piece.Min.X) / 2 });
            Set(k, "Misc", new Vector4((int)piece.Part, p.Touchpad, p.MuteLed, piece.Alpha));
            _gl.DrawElements(start, count);
        }
    }

    public void Dispose()
    {
        _gl.DeleteFrame(_frame);
        _gl.DeleteProgram(_program);
        _gl.DeleteProgram(_glow);
        _gl.DeleteProgram(_veil);
        _gl.DeleteProgram(_sparks);
        if (_hammer is { } hammer)
        {
            _gl.DeleteProgram(hammer);
        }

        _gl.DeleteVertexArray(_array);
        _gl.DeleteVertexArray(_empty);
        _gl.DeleteBuffer(_vertices);
        _gl.DeleteBuffer(_indices);
        _gl.DeleteTexture(_label);

        foreach (var texture in _materials.SelectMany(m => m))
        {
            _gl.DeleteTexture(texture);
        }
    }
}
