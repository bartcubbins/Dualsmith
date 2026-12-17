// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Pad3D;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>A selectable overlay theme.</summary>
public sealed partial class ThemeTile : UserControl
{
    private readonly Setting<string> _theme;
    private readonly string _id;

    public ThemeTile(Setting<string> theme, string id, string name, PadSkin skin)
    {
        _theme = theme;
        _id = id;
        InitializeComponent();
        Shell.Background = PaintBrushes.Create(skin);
        Center.Background = Ui.ToBrush(skin.Center);
        Words.Text = Loc.T(name);
        AutomationProperties.SetName(Tile, Words.Text);
        Ui.Bind(theme, nameof(theme.Value), Show);
    }

    private void Show() => Tile.IsChecked = _theme.Value == _id;

    private void Choose(object sender, RoutedEventArgs e)
    {
        _theme.Value = _id;
        // Undo the toggle caused by the click.
        Show();
    }
}
