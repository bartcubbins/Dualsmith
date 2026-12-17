// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;

namespace Dualsmith.Controls;

/// <summary>Top of a tab: the current state and the main action.</summary>
[ContentProperty(Name = nameof(Children))]
public sealed partial class Lead : UserControl
{
    public Lead() => InitializeComponent();

    public UIElementCollection Children => Actions.Children;

    public string Glyph
    {
        get => Sign.Glyph;
        set => Sign.Glyph = value;
    }

    /// <summary>Collapsed while empty.</summary>
    public string State
    {
        get => Words.Text;
        set => BoundText.SetText(Words, value);
    }
}
