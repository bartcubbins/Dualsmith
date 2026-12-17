// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls.Pad3D;
using Dualsmith.Pad3D;
using SkiaSharp;
using Uno.WinUI.Graphics2DSK;
using Windows.Foundation;

namespace Dualsmith.Controls;

/// <summary>Displays the rendered controller at the size of the view.</summary>
internal sealed partial class PadCanvas : SKCanvasElement, IDisposable
{
    private readonly PadRenderer _renderer;
    private readonly int _width, _height;
    private readonly byte[] _pixels;
    private SKImage? _picture;

    /// <param name="width">Size in pixels, like <paramref name="height"/>.</param>
    /// <param name="scale">DPI scale of the monitor.</param>
    public PadCanvas(PadRenderer renderer, int width, int height, float scale)
    {
        (_renderer, _width, _height) = (renderer, width, height);
        _pixels = new byte[width * height * 4];
        IsHitTestVisible = false;
        (Width, Height) = (width / scale, height / scale);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        RenderTransformOrigin = new Point(0.5, 0.5);
    }

    public void Draw(PadPose pose)
    {
        _renderer.Draw(pose, _width, _height, _pixels);
        // Uno keeps a reference while drawing.
        _picture?.Dispose();
        _picture = SKImage.FromPixelCopy(
            new SKImageInfo(_width, _height, SKColorType.Rgba8888, SKAlphaType.Premul), _pixels);
        Invalidate();
    }

    protected override void RenderOverride(SKCanvas canvas, Size area)
    {
        if (_picture == null) return;

        // The first row is at the bottom. Always use linear filtering, because the controller floats by fractions of a
        // pixel and would jump otherwise. At whole pixels the result is equally sharp.
        canvas.Translate(0, (float)area.Height);
        canvas.Scale(1, -1);
        canvas.DrawImage(
            _picture,
            new SKRect(0, 0, (float)area.Width, (float)area.Height),
            new SKSamplingOptions(SKFilterMode.Linear));
    }

    public void Place(PadPlace place)
    {
        RenderTransform = new CompositeTransform
        {
            ScaleX = place.Scale,
            ScaleY = place.Scale,
            TranslateX = place.Middle.X - Width / 2,
            TranslateY = place.Middle.Y - Height / 2
        };
        Opacity = place.Opacity;
    }

    /// <summary>Resets to filling the view at full resolution.</summary>
    public void Reset()
    {
        RenderTransform = null;
        Opacity = 1;
    }

    // Hides the unused member of the Uno base class.
    public new void Dispose()
    {
        _picture?.Dispose();
        _picture = null;
    }
}
