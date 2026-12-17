// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>All controller buttons as chips that show which ones have been pressed.</summary>
public sealed partial class ButtonChips : UserControl
{
    private const int Columns = 10;

    private (Buttons Button, Border Field, TextBlock Text)[] _chips = [];
    private string[] _shown = [];

    public ButtonChips() => IsTabStop = false;

    public void Show((Buttons Button, string Name)[] buttons)
    {
        var grid = new Grid { ColumnSpacing = 8, RowSpacing = 8 };
        for (var i = 0; i < Columns; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition());
        }

        for (var i = 0; i < buttons.Length; i += Columns)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        // The touchpad has the longest name and takes two cells.
        var wide = Array.FindIndex(buttons, b => b.Button == Buttons.Touchpad);
        _shown = new string[buttons.Length];
        _chips = [.. buttons.Select((b, i) =>
        {
            var name = b.Button == Buttons.Touchpad ? Loc.T("common.Touchpad") : b.Name.Replace("D-pad ", "");
            var text = new TextBlock { Text = name };
            // Shrink long names in a narrow window.
            var fits = new Viewbox
            {
                Child = text,
                StretchDirection = StretchDirection.DownOnly,
                Margin = new Thickness(3, 0, 3, 0)
            };
            var field = new Border { Child = fits };
            var place = wide >= 0 && i > wide ? i + 1 : i;

            Grid.SetColumn(field, place % Columns);
            Grid.SetRow(field, place / Columns);
            Grid.SetColumnSpan(field, i == wide ? 2 : 1);
            grid.Children.Add(field);

            return (b.Button, field, text);
        })];
        Content = grid;
        Update(Buttons.None, Buttons.None, Buttons.None);
    }

    public void Update(Buttons held, Buttons seen, Buttons bounced)
    {
        for (var i = 0; i < _chips.Length; i++)
        {
            var (button, field, text) = _chips[i];
            var style = (held & button) != 0 ? "KeyHeldStyle"
                : (bounced & button) != 0 ? "KeyBouncedStyle"
                : (seen & button) != 0 ? "KeySeenStyle"
                : "KeyStyle";
            if (_shown[i] == style) continue;

            _shown[i] = style;
            field.Style = Ui.Style(style);
            text.Style = Ui.Style(style == "KeyHeldStyle" ? "KeyTextHeldStyle" : "KeyTextStyle");
        }
    }
}
