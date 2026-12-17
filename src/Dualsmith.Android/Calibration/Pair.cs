// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Views;

namespace Dualsmith.Droid;

/// <summary>Two pictures side by side, each with a name above and its state below.</summary>
internal sealed class Pair
{
    private readonly TextView _leftName, _rightName;

    public TextView LeftState { get; } = Ui.Note();
    public TextView RightState { get; } = Ui.Note();
    public View View { get; }

    /// <param name="below">Optional content below each state.</param>
    public Pair(string leftName, View left, string rightName, View right, (View Left, View Right)? below = null)
    {
        _leftName = Ui.Text(leftName);
        _rightName = Ui.Text(rightName);

        foreach (var text in new[] { _leftName, _rightName, LeftState, RightState })
        {
            text.Gravity = GravityFlags.CenterHorizontal;
        }

        // Always reserve two lines, so that the layout does not jump.
        LeftState.SetMinLines(2);
        RightState.SetMinLines(2);
        View = Ui.Columns(
            Ui.Stack(8, [_leftName, left, LeftState, .. below is { } l ? new[] { l.Left } : []]),
            Ui.Stack(8, [_rightName, right, RightState, .. below is { } r ? new[] { r.Right } : []]));
    }

    /// <summary>Highlights the stick being adjusted, 0 = left, null = none.</summary>
    public void Choose(int? which)
    {
        _leftName.SetTextColor(which == 0 ? Ui.Accent : Ui.OnSurface);
        _rightName.SetTextColor(which == 1 ? Ui.Accent : Ui.OnSurface);
    }
}
