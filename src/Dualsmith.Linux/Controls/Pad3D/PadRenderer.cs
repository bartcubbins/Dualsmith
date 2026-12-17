// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Pad3D;

namespace Dualsmith.Controls.Pad3D;

/// <summary>
/// Renders the controller with OpenGL and returns the pixels. Can be created on any thread, but must be used by a
/// single one.
/// </summary>
public sealed class PadRenderer : IDisposable
{
    private readonly OffscreenGl _card = new();
    private readonly PadDrawing _drawing;
    private (int Frame, int Color, int Depth) _finished;
    private (int Width, int Height) _size;

    public IEnumerable<PadPiece> Pieces { get; }

    public PadRenderer(PadModel model)
    {
        var data = new PadData(model);
        Pieces = data.Pieces;
        using var _ = _card.MakeCurrent();
        _drawing = new PadDrawing(_card.Gl, data);
    }

    /// <param name="pixels">RGBA, bottom row first.</param>
    /// <param name="desk">Draw the shadow behind the controller.</param>
    internal void Draw(PadPose pose, int width, int height, Span<byte> pixels, bool desk = true)
    {
        using var _ = _card.MakeCurrent();
        if (_size != (width, height))
        {
            // No-op if not created yet.
            _card.Gl.DeleteFrame(_finished);
            _finished = _card.Gl.NewFrame(0, width, height);
            _size = (width, height);
        }

        _drawing.Draw(_finished.Frame, width, height, pose, desk);
        _card.Gl.Read(width, height, pixels);
    }

    /// <returns>RGBA, top row first.</returns>
    public byte[] Read(PadPose pose, int width, int height, bool desk = true)
    {
        var row = width * 4;
        var pixels = new byte[row * height];
        Draw(pose, width, height, pixels, desk);

        var upright = new byte[pixels.Length];
        for (var y = 0; y < height; y++)
        {
            pixels.AsSpan((height - 1 - y) * row, row).CopyTo(upright.AsSpan(y * row));
        }

        return upright;
    }

    public void Dispose()
    {
        using (_card.MakeCurrent())
        {
            _drawing.Dispose();
            _card.Gl.DeleteFrame(_finished);
        }

        _card.Dispose();
    }
}
