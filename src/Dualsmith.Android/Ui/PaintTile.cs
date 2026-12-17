// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using Android.Graphics;
using Android.Text;
using Android.Views;
using Dualsmith.Pad3D;
using Google.Android.Material.Card;
using Path = Android.Graphics.Path;

namespace Dualsmith.Droid;

/// <summary>Preview of a skin with two dots for the middle part and the buttons.</summary>
internal sealed class PaintView() : View(Ui.Context)
{
    private const int HeightDp = 44, DotDp = 12;

    private readonly Paint _paint = new(PaintFlags.AntiAlias);
    private readonly RectF _place = new();
    private readonly Path _corners = new();
    private PadSkin? _skin;

    public void Show(PadSkin skin)
    {
        if (skin == _skin) return;

        _skin = skin;
        Invalidate();
    }

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec) =>
        SetMeasuredDimension(MeasureSpec.GetSize(widthMeasureSpec), Ui.Dp(HeightDp));

    protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
    {
        _place.Set(0, 0, w, h);
        _corners.Reset();
        _corners.AddRoundRect(
            _place, Ui.Dp(EffectTiles.PictureCorner), Ui.Dp(EffectTiles.PictureCorner), Path.Direction.Cw!);
    }

    private static Color Opaque(int color) => Color.Rgb(color >> 16 & 255, color >> 8 & 255, color & 255);

    protected override void OnDraw(Canvas canvas)
    {
        if (_skin is not { } skin) return;

        var (end, stops) = PaintSample.Of(skin);
        using var gradient = new LinearGradient(
            0,
            0,
            end.X * Width,
            end.Y * Height,
            [.. stops.Select(s => (int)Opaque(s.Color))],
            [.. stops.Select(s => (float)s.At)],
            Shader.TileMode.Clamp!);
        _paint.SetShader(gradient);
        canvas.DrawPath(_corners, _paint);
        _paint.SetShader(null);

        float dot = Ui.Dp(DotDp), edge = Ui.Dp(6);
        Dot(canvas, skin.Keys, Width - edge - dot / 2, dot);
        Dot(canvas, skin.Center, Width - edge - dot * 1.7f, dot);
    }

    private void Dot(Canvas canvas, int color, float x, float size)
    {
        var y = Height - Ui.Dp(6) - size / 2;
        // Also visible on the same colour.
        _paint.Color = Color.Argb(110, 255, 255, 255);
        canvas.DrawCircle(x, y, size / 2, _paint);
        _paint.Color = Opaque(color);
        canvas.DrawCircle(x, y, size / 2 - Ui.Dp(1), _paint);
    }
}

/// <summary>A selectable skin or finish.</summary>
internal sealed class PaintTile : MaterialCardView
{
    // Concentric corners, as in EffectTiles.
    private const int Corner = 12, Edge = Corner - EffectTiles.PictureCorner;

    private readonly Func<bool> _isChosen;

    public bool IsChosen => _isChosen();

    public PaintTile(
        INotifyPropertyChanged vm, Func<string> name, Func<PadSkin> skin, Func<bool> isChosen, Action choose)
        : base(Ui.Context)
    {
        _isChosen = isChosen;
        CardElevation = 0;
        Radius = Ui.Dp(Corner);
        StrokeColor = Ui.Accent;

        var picture = new PaintView();
        var words = Ui.Note();
        words.SetTextAppearance(Ui.Themed(Resource.Attribute.textAppearanceLabelSmall));
        words.SetMaxLines(2);
        words.Ellipsize = TextUtils.TruncateAt.End;
        words.Gravity = GravityFlags.Center;

        var inside = Ui.Stack(4, picture, words);
        inside.SetPadding(Ui.Dp(Edge), Ui.Dp(Edge), Ui.Dp(Edge), Ui.Dp(Edge));
        AddView(inside);
        Click += (_, _) => choose();
        Ui.Bind(vm, () =>
        {
            picture.Show(skin());
            words.Show(name());
            ContentDescription = words.Text;
            StrokeWidth = IsChosen ? Ui.Dp(2) : 0;
            SetCardBackgroundColor(IsChosen ? Ui.Chosen : Ui.Raised);
            words.SetTextColor(IsChosen ? Ui.OnChosen : Ui.Muted);
        });
    }
}
