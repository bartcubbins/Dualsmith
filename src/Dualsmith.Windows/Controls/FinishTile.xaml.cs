// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Pad3D;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>A finish of the shell, shown in the current colours.</summary>
public sealed partial class FinishTile : UserControl
{
    private readonly PaintViewModel _vm;
    private readonly PadFinish _finish;

    /// <param name="name">Text key.</param>
    public FinishTile(PaintViewModel vm, PadFinish finish, string name)
    {
        _vm = vm;
        _finish = finish;
        InitializeComponent();
        Words.Text = Loc.T(name);
        AutomationProperties.SetName(Tile, Words.Text);
        Ui.Bind(vm, "", Show);
    }

    private void Show()
    {
        Sample.Background = PaintBrushes.Create(PaintViewModel.ApplyFinish(_vm.Now, _finish));
        Tile.IsChecked = _vm.Finish.Value == _finish;
    }

    private void Choose(object sender, RoutedEventArgs e)
    {
        _vm.Finish.Value = _finish;
        // Undo the toggle caused by the click.
        Show();
    }
}
