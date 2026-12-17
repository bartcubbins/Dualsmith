// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using System.Diagnostics;
using Android.Graphics;
using Android.Text;
using Android.Views;
using Dualsmith.Core;
using Dualsmith.Core.Effects;
using Dualsmith.ViewModels;
using Google.Android.Material.Card;
using Path = Android.Graphics.Path;

namespace Dualsmith.Droid;

/// <summary>Draws an <see cref="EffectPicture"/>.</summary>
internal sealed class EffectView : View
{
    private readonly EffectPicture _effect;

    private readonly Bitmap _picture = Bitmap.CreateBitmap(
        EffectPicture.Width, EffectPicture.Height, Bitmap.Config.Argb8888!)!;

    private readonly Paint _paint = new(PaintFlags.AntiAlias | PaintFlags.FilterBitmap);
    private readonly RectF _place = new();
    private readonly Path _corners = new();

    public bool Moves => _effect.Moves;

    public EffectView(EffectPicture effect) : base(Ui.Context)
    {
        _effect = effect;
        // The picture is BGRA, as used by Windows.
        _paint.SetColorFilter(new ColorMatrixColorFilter(new ColorMatrix([
            0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 1, 0
        ])));
        Draw(0);
    }

    /// <param name="passed">Seconds since the last frame, 0 to only apply new colours.</param>
    public void Draw(double passed)
    {
        _effect.Draw(passed);
        using var pixels = Java.Nio.ByteBuffer.Wrap(_effect.Pixels)!;
        _picture.CopyPixelsFromBuffer(pixels);
        Invalidate();
    }

    /// <summary>Player LEDs must keep their aspect ratio, gradients can be stretched.</summary>
    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
    {
        const int stripDp = 32;
        var width = MeasureSpec.GetSize(widthMeasureSpec);
        SetMeasuredDimension(
            width,
            _effect is PlayerLightsPicture ? width * EffectPicture.Height / EffectPicture.Width : Ui.Dp(stripDp));
    }

    protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
    {
        _place.Set(0, 0, w, h);
        _corners.Reset();
        _corners.AddRoundRect(
            _place, Ui.Dp(EffectTiles.PictureCorner), Ui.Dp(EffectTiles.PictureCorner), Path.Direction.Cw!);
    }

    protected override void OnDraw(Canvas canvas)
    {
        canvas.ClipPath(_corners);
        canvas.DrawBitmap(_picture, null, _place, _paint);
    }
}

/// <summary>Selectable effects with a preview. Only the selected one is animated.</summary>
internal sealed class EffectTiles
{
    private const int FrameMs = 40, Gap = 8;

    // Concentric corners, so that the border around the picture has an even width.
    private const int Corner = 12, Edge = 6;
    public const int PictureCorner = Corner - Edge;

    private readonly List<(EffectTile Tile, EffectView Picture)> _tiles = [];
    private readonly Func<object> _look;
    private readonly Func<bool> _isOn;
    private object? _drawn;
    private long _last = Stopwatch.GetTimestamp();

    public View View { get; }

    /// <param name="isOn">False if the effect is turned off: pale and not animated.</param>
    public EffectTiles(EffectSet effects, INotifyPropertyChanged vm, Func<bool> isOn)
    {
        (_look, _isOn) = (effects.Look, isOn);
        var columns = Columns(effects.Tiles.Count);
        var rows = effects.Tiles.Chunk(columns).Select(row => Ui.Columns(
            Gap,
            [
                .. row.Select(tile => Card(tile, vm)),
                .. Enumerable.Range(0, columns - row.Length).Select(_ => new Space(Ui.Context))
            ]));
        View = Ui.Stack(Gap, [.. rows]);
        Ui.Bind(vm, () => View.Alpha = isOn() ? 1 : 0.45f);
    }

    // Uses as few rows as possible, with a similar number of tiles in each.
    private static int Columns(int tiles)
    {
        var c = Ui.Context.Resources!.Configuration!;
        // In landscape the model takes half of the screen.
        var width = c.ScreenWidthDp > c.ScreenHeightDp ? c.ScreenWidthDp / 2 : c.ScreenWidthDp;
        var max = width < 330 ? 2
            : width < 380 || c.FontScale > 1.15f ? 3
            : 4;
        var rows = (tiles + max - 1) / max;

        return (tiles + rows - 1) / rows;
    }

    private MaterialCardView Card(EffectTile tile, INotifyPropertyChanged vm)
    {
        var picture = new EffectView(tile.Picture);
        _tiles.Add((tile, picture));
        var name = Ui.Note(tile.Text);
        name.SetTextAppearance(Ui.Themed(Resource.Attribute.textAppearanceLabelSmall));
        name.SetMinLines(2);
        name.SetMaxLines(2);
        name.Ellipsize = TextUtils.TruncateAt.End;
        // For long German words.
        name.HyphenationFrequency = HyphenationFrequency.Full;
        name.Gravity = GravityFlags.Center;

        var inside = Ui.Stack(4, picture, name);
        inside.SetPadding(Ui.Dp(Edge), Ui.Dp(Edge), Ui.Dp(Edge), Ui.Dp(4));
        var card = new MaterialCardView(Ui.Context)
        {
            CardElevation = 0,
            Radius = Ui.Dp(Corner),
            StrokeColor = Ui.Accent,
            ContentDescription = Loc.T(tile.Text)
        };
        card.AddView(inside);
        card.Click += (_, _) => tile.Choose();
        Ui.Bind(vm, () =>
        {
            var chosen = tile.IsChosen();
            card.StrokeWidth = chosen ? Ui.Dp(2) : 0;
            card.SetCardBackgroundColor(chosen ? Ui.Chosen : Ui.Raised);
            name.SetTextColor(chosen ? Ui.OnChosen : Ui.Muted);
        });

        return card;
    }

    /// <summary>Called for every frame.</summary>
    public void Update()
    {
        var passed = Stopwatch.GetElapsedTime(_last).TotalSeconds;
        if (passed * 1000 < FrameMs) return;

        _last = Stopwatch.GetTimestamp();
        var look = _look();
        var changed = !look.Equals(_drawn);
        _drawn = look;

        foreach (var (tile, picture) in _tiles)
        {
            var plays = picture.Moves && _isOn() && tile.IsChosen();
            if (plays || changed)
            {
                picture.Draw(plays ? Math.Min(passed, 0.1) : 0);
            }
        }
    }
}
