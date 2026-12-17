// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Controls.Pad3D;
using Dualsmith.Core;
using Dualsmith.Pad3D;
using Microsoft.Graphics.DirectX;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Windows.Win32.Graphics.Direct3D11;

namespace Dualsmith.Controls;

/// <summary>
/// Lightbar glow behind the window or the tray popup. The glow of one side is rendered once per size and shown twice,
/// so that only position and colour change afterwards. Optionally shows <see cref="Waves"/> and seasonal
/// <see cref="Snow"/>.
/// </summary>
public sealed partial class PageLight : Grid
{
    // Far enough to the left to have no effect.
    private const float NoMenu = -1000;

    // The range of the glow in centimetres: sideways and up, and down.
    private const float Far = 23, FarDown = 13;

    private CompositionGraphicsDevice? _graphics;
    private Stencil? _beam, _waves, _snow;
    private SpriteVisual? _left, _right;
    private ContainerVisual? _stage;
    private (Vector2 Size, Vector2 At, Vector2 Picture, float Scale) _place;

    /// <summary>
    /// Used behind the whole window: waves are weaker behind the menu and stop while the window is inactive. The popup
    /// closes instead.
    /// </summary>
    public bool IsOfWindow { get; set; }

    /// <summary>Limits the waves to the upper part. NaN = full height.</summary>
    public double WavesHeight { get; set; } = double.NaN;

    public PageLight() => IsHitTestVisible = false;

    /// <param name="picture">Element that shows the controller. Its parent must not be animated.</param>
    /// <param name="light">Lightbar colour, 0..1 per channel.</param>
    internal void Show(PadRenderer renderer, FrameworkElement picture, PadPose pose, Vector3 light)
    {
        // Use the layout position. The floating animation would change it in every frame and cause the shape to be
        // drawn
        // again.
        if (VisualTreeHelper.GetParent(picture) is not UIElement parent) return;

        var at = parent
            .TransformToVisual(this)
            .TransformPoint(new Windows.Foundation.Point(picture.ActualOffset.X, picture.ActualOffset.Y));
        var place = (new Vector2((float)ActualWidth, (float)ActualHeight), new Vector2((float)at.X, (float)at.Y),
            new Vector2(
                (float)picture.ActualWidth, (float)picture.ActualHeight), (float)(XamlRoot?.RasterizationScale ?? 1));
        if (_beam == null || place != _place)
        {
            if (place.Item1.X < 16 || place.Item1.Y < 16) return;

            Hide();
            _place = place;
            Prepare(renderer, pose);
        }

        var (left, right) = pose.LightFrom(place.Item3.X / place.Item3.Y);
        PlaceAt(_left!, left);
        PlaceAt(_right!, right);

        // A dim light is the same colour with less opacity, because dark colours look dirty.
        var lamp = Vector3.Clamp(light, Vector3.Zero, Vector3.One);
        var max = MathF.Max(lamp.X, MathF.Max(lamp.Y, lamp.Z));
        _beam!.Paint(max <= 0 ? default : lamp / max, max);
    }

    // The glow follows the rotation of the controller. slot: position in the picture of the controller, -1..1, up is
    // positive.
    private void PlaceAt(SpriteVisual beam, Vector2 slot)
    {
        var at = _place.At + new Vector2(1 + slot.X, 1 - slot.Y) / 2 * _place.Picture - _beam!.Middle;
        // Round to whole pixels to avoid resampling.
        var offset = new Vector3(Vector2.Round(at * _place.Scale) / _place.Scale, 0);
        if (beam.Offset != offset)
        {
            beam.Offset = offset;
        }
    }

    /// <summary>Draws waves and snow. Call after <see cref="Show"/>.</summary>
    /// <param name="strength">Strength of the waves, 0..1. Snow is only shown at full strength.</param>
    /// <param name="now">Current time in seconds.</param>
    internal unsafe void ShowWaves(PadRenderer renderer, Vector3 light, float strength, double now)
    {
        if (_beam == null) return;

        // Without animations there is no snow, as static flakes would look odd.
        var snows =
            IsOfWindow && strength >= 1 && Floating.IsAllowed && Snow.IsSnowing(AppServices.Settings.Settings);
        var isNew = _waves == null;
        if (!isNew && snows != (_snow != null))
        {
            // Recreated with the next frame.
            Hide();
            return;
        }

        var lines = double.IsNaN(WavesHeight) ? _place.Size : _place.Size with { Y = (float)WavesHeight };
        _waves ??= OnAll(lines);
        if (snows)
        {
            _snow ??= OnAll(_place.Size);
        }

        var isSeen = !IsOfWindow || App.Window is { IsInFront: true };
        if (isNew || Floating.IsAllowed && isSeen && Waves.Step(now))
        {
            var scale = _place.Scale;
            var menu = (IsOfWindow ? _place.At.X : NoMenu) * scale;
            _waves.Draw((texture, part) => renderer.DrawWaves(texture, part, scale, menu));
            _snow?.Draw((texture, part) => renderer.DrawSnow(texture, part, scale, menu));
        }

        var isDark = ActualTheme == ElementTheme.Dark;
        _waves.Paint(Waves.GetColor(light, isDark), strength);
        _snow?.Paint(Snow.GetColor(isDark), 1);
    }

    // Fades from the top of the page to the bottom.
    private Stencil OnAll(Vector2 size)
    {
        var stencil = new Stencil(_graphics!, _stage!.Compositor, size, _place.Scale);
        stencil.ShowOn(_stage);
        return stencil;
    }

    private unsafe void Prepare(PadRenderer renderer, PadPose pose)
    {
        var (size, _, picture, scale) = _place;
        var compositor = ElementCompositionPreview.GetElementVisual(this).Compositor;
        _graphics = CompositionSurface.DeviceFor(compositor, renderer);
        _stage = compositor.CreateContainerVisual();
        _stage.Size = size;
        // The glow extends beyond the page.
        _stage.Clip = compositor.CreateInsetClip();

        // In centimetres on the wall behind the controller, like in the shader.
        var perPoint = 2 * new PadPose { Distance = pose.Distance }.WallSize(picture.X / picture.Y) / picture;
        var all = new Vector2(2 * Far, Far + FarDown);
        _beam = new Stencil(_graphics, compositor, all / perPoint, scale) { Middle = new Vector2(Far) / perPoint };
        _beam.Draw((texture, part) => renderer.DrawLight(texture, part, new(-Far, Far, all.X, -all.Y)));
        _left = _beam.ShowOn(_stage);
        _right = _beam.ShowOn(_stage);
        ElementCompositionPreview.SetElementChildVisual(this, _stage);
    }

    public void Hide()
    {
        if (_beam == null) return;

        ElementCompositionPreview.SetElementChildVisual(this, null);
        _beam.Dispose();
        _waves?.Dispose();
        _snow?.Dispose();
        _stage?.Dispose();
        _beam = _waves = _snow = null;
        _left = _right = null;
        _graphics = null;
        _stage = null;
    }

    // Alpha mask that is coloured with a brush.
    private sealed class Stencil : IDisposable
    {
        public unsafe delegate void Drawing(ID3D11Texture2D* texture, TexturePart part);

        private readonly CompositionDrawingSurface _surface;
        private readonly CompositionColorBrush _color;
        private readonly CompositionMaskBrush _brush;
        private readonly Vector2 _size;
        private readonly int _width, _height;

        /// <summary>Anchor point in logical pixels.</summary>
        public Vector2 Middle { get; init; }

        /// <param name="size">In logical pixels.</param>
        public Stencil(CompositionGraphicsDevice graphics, Compositor compositor, Vector2 size, float scale)
        {
            _size = size;
            (_width, _height) = ((int)MathF.Ceiling(size.X * scale), (int)MathF.Ceiling(size.Y * scale));
            _surface = graphics.CreateDrawingSurface(
                new Windows.Foundation.Size(_width, _height),
                DirectXPixelFormat.A8UIntNormalized,
                DirectXAlphaMode.Premultiplied);
            _brush = compositor.CreateMaskBrush();
            _brush.Mask = compositor.CreateSurfaceBrush(_surface);
            _brush.Source = _color = compositor.CreateColorBrush();
        }

        public unsafe void Draw(Drawing draw) =>
            CompositionSurface.Draw(_surface, (texture, x, y) => draw(texture, new(x, y, _width, _height)));

        /// <summary>Adds the picture on top.</summary>
        public SpriteVisual ShowOn(ContainerVisual stage)
        {
            var sprite = stage.Compositor.CreateSpriteVisual();
            sprite.Size = _size;
            sprite.Brush = _brush;
            stage.Children.InsertAtTop(sprite);

            return sprite;
        }

        public void Paint(Vector3 color, float strength)
        {
            var shown = Windows.UI.Color.FromArgb(Byte(strength), Byte(color.X), Byte(color.Y), Byte(color.Z));
            if (_color.Color != shown)
            {
                _color.Color = shown;
            }

            static byte Byte(float v) => (byte)MathF.Round(v * 255);
        }

        public void Dispose()
        {
            _brush.Dispose();
            _color.Dispose();
            _surface.Dispose();
        }
    }
}
