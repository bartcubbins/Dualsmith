// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Dualsmith.Core;
using Orientation = Android.Widget.Orientation;

namespace Dualsmith.Droid;

/// <summary>A row of <see cref="Segments"/>, or a separate tile.</summary>
internal sealed class Segment : FrameLayout
{
    private const double Outer = 20, Inner = 4;
    private const int PressedAlpha = 26;

    private readonly GradientDrawable _shape = new();
    private (bool First, bool Last)? _place;
    private bool _chosen;

    /// <param name="click">Null if only its content is interactive.</param>
    public Segment(View content, Action? click = null) : base(Ui.Context)
    {
        SetPadding(Ui.Dp(16), Ui.Dp(12), Ui.Dp(16), Ui.Dp(12));
        SetMinimumHeight(Ui.Dp(60));
        AddView(
            content, new LayoutParams(LayoutParams.MatchParent, LayoutParams.WrapContent, GravityFlags.CenterVertical));
        _shape.SetColor(Ui.Raised);
        // All corners are rounded by default.
        Shape();

        if (click == null)
        {
            Background = _shape;
        }
        else
        {
            Background = new RippleDrawable(
                ColorStateList.ValueOf(Ui.Faded(Ui.OnSurface, PressedAlpha)), _shape, null);
            Click += (_, _) => click();
        }
    }

    /// <summary>Highlights the selected list item.</summary>
    public bool IsChosen
    {
        set
        {
            if (_chosen == value) return;

            _chosen = value;
            _shape.SetColor(value ? Ui.Chosen : Ui.Raised);
            Shape();
        }
    }

    public void Place(bool first, bool last)
    {
        if (_place == (first, last)) return;

        _place = (first, last);
        Shape();
    }

    private void Shape()
    {
        var (first, last) = _place ?? (true, true);
        float top = Ui.Dp(first || _chosen ? Outer : Inner), bottom = Ui.Dp(last || _chosen ? Outer : Inner);
        _shape.SetCornerRadii([top, top, top, top, bottom, bottom, bottom, bottom]);
    }
}

/// <summary>
/// Segmented list in the current Material 3 style: small gaps between the rows and large outer corners. If a row is
/// hidden, the next one takes over its corners.
/// </summary>
internal class Segments : LinearLayout
{
    public Segments(params Segment[] rows) : base(Ui.Context)
    {
        Orientation = Orientation.Vertical;
        var gap = new GradientDrawable();
        gap.SetColor(Color.Transparent);
        gap.SetSize(0, Ui.Dp(2));
        SetDividerDrawable(gap);
        ShowDividers = ShowDividers.Middle;

        foreach (var row in rows)
        {
            Add(row);
        }
    }

    public void Add(Segment row) =>
        AddView(row, new LayoutParams(LayoutParams.MatchParent, LayoutParams.WrapContent));

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
    {
        var shown = Enumerable.Range(0, ChildCount)
            .Select(GetChildAt)
            .OfType<Segment>()
            .Where(row => row.Visibility != ViewStates.Gone)
            .ToList();

        for (var i = 0; i < shown.Count; i++)
        {
            shown[i].Place(i == 0, i == shown.Count - 1);
        }

        base.OnMeasure(widthMeasureSpec, heightMeasureSpec);
    }
}

/// <summary>Names with their values. A row is added when its first value arrives.</summary>
internal sealed class InfoList : Segments
{
    private readonly Dictionary<string, TextView> _values = [];

    public void Set(string name, string value, int icon = 0, Action? click = null)
    {
        value = Loc.T(value);

        if (_values.TryGetValue(name, out var known))
        {
            known.Show(value);
            return;
        }

        Add(Ui.Row(icon, name, out var shown, click == null ? 0 : Resource.Drawable.ic_next, click));
        shown.Text = value;
        _values[name] = shown;
    }
}
