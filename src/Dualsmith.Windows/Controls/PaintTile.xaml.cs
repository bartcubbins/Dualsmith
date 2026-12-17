// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Pad3D;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>A selectable skin of the controller.</summary>
public sealed partial class PaintTile : UserControl
{
    private readonly PaintViewModel _vm;
    private readonly string _id;

    /// <param name="skin">Returns its appearance, which changes for custom skins.</param>
    /// <param name="name">Text key. Null for the name of the skin.</param>
    public PaintTile(PaintViewModel vm, string id, Func<PadSkin> skin, string? name = null)
    {
        _vm = vm;
        _id = id;
        InitializeComponent();
        var showPicture = Picture.Follow(skin, 160);
        Ui.Bind(vm, "", () =>
        {
            showPicture();
            Words.Text = Loc.T(name ?? skin().Name);
            AutomationProperties.SetName(Tile, Words.Text);
            ToolTipService.SetToolTip(Tile, Words.Text);
            Show();
        });
    }

    private void Show() => Tile.IsChecked = _vm.Chosen.Value == _id;

    private void Choose(object sender, RoutedEventArgs e)
    {
        _vm.Chosen.Value = _id;
        // Undo the toggle caused by the click.
        Show();
    }
}
