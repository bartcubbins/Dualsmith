// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Controls.Pad3D;
using Dualsmith.Pad3D;
using Microsoft.Graphics.DirectX;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Windows.Win32.Graphics.Direct3D11;

namespace Dualsmith.Controls;

/// <summary>
/// Displays the rendered controller at the size of the view. Unlike SwapChainPanel it blends with its background.
/// </summary>
internal sealed partial class PadCanvas : Grid, IDisposable
{
    private readonly PadRenderer _renderer;
    private readonly CompositionDrawingSurface _surface;
    private readonly SpriteVisual _sprite;
    private readonly int _width, _height;

    /// <param name="width">Size in pixels, like <paramref name="height"/>.</param>
    /// <param name="scale">DPI scale of the monitor.</param>
    public PadCanvas(PadRenderer renderer, int width, int height, float scale)
    {
        (_renderer, _width, _height) = (renderer, width, height);
        IsHitTestVisible = false;

        var compositor = ElementCompositionPreview.GetElementVisual(this).Compositor;
        _surface = CompositionSurface.DeviceFor(compositor, renderer).CreateDrawingSurface(
            new Windows.Foundation.Size(width, height),
            DirectXPixelFormat.B8G8R8A8UIntNormalized,
            DirectXAlphaMode.Premultiplied);
        _sprite = compositor.CreateSpriteVisual();
        _sprite.Size = new Vector2(width, height) / scale;
        _sprite.Brush = compositor.CreateSurfaceBrush(_surface);
        ElementCompositionPreview.SetElementChildVisual(this, _sprite);
    }

    public unsafe void Draw(PadPose pose)
    {
        var picture = _renderer.Draw(pose, _width, _height);
        CompositionSurface.Draw(_surface, (texture, x, y) =>
            _renderer.Context->CopySubresourceRegion(
                (ID3D11Resource*)texture, 0, x, y, 0, (ID3D11Resource*)picture, 0, (D3D11_BOX*)null));
    }

    public void Place(PadPlace place)
    {
        _sprite.AnchorPoint = new Vector2(0.5f);
        _sprite.Offset = new Vector3(place.Middle, 0);
        _sprite.Scale = new Vector3(place.Scale, place.Scale, 1);
        _sprite.Opacity = place.Opacity;
    }

    /// <summary>Resets to filling the view at full resolution.</summary>
    public void Reset()
    {
        _sprite.AnchorPoint = default;
        _sprite.Offset = default;
        _sprite.Scale = Vector3.One;
        _sprite.Opacity = 1;
    }

    public void Dispose()
    {
        ElementCompositionPreview.SetElementChildVisual(this, null);
        _sprite.Brush.Dispose();
        _sprite.Dispose();
        _surface.Dispose();
    }
}
