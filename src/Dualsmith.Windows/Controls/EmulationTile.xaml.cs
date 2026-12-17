// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>A type of emulated controller with a description.</summary>
public sealed partial class EmulationTile : UserControl
{
    private readonly EmulationViewModel _vm;

    private EmulationChoice Choice { get; }
    private string Note { get; }
    private double TitleOpacity { get; }

    private string Glyph => Choice.Target switch
    {
        EmulationTarget.None => "\uE711",
        EmulationTarget.DualSense => "\uE88E",
        _ => "\uE7FC",
    };

    /// <param name="obstacle">Why it is unavailable, or empty.</param>
    public EmulationTile(EmulationViewModel vm, EmulationChoice choice, bool isBluetooth, string obstacle)
    {
        var canChoose = obstacle == "";
        _vm = vm;
        Choice = choice;
        var all = Loc.T(isBluetooth ? choice.Text : choice.WithCable);
        var isLong = choice.Target == EmulationTarget.DualSense;
        var use = isLong ? Loc.T(isBluetooth ? "emulation.AllAsWithACable" : "emulation.RarelyNeededWithACable") : all;
        Note = canChoose ? use : obstacle;
        // The reason below it stays readable.
        TitleOpacity = canChoose ? 1 : 0.45;
        InitializeComponent();

        if (isLong)
        {
            ToolTipService.SetToolTip(Tile, all);
        }

        Ui.Bind(vm, nameof(vm.Running), Show);
        Ui.Bind(vm, nameof(vm.IsSwitching), () =>
        {
            Show();
            Tile.IsEnabled = canChoose && !vm.IsSwitching;
        });
    }

    private void Show() => Tile.IsChecked = _vm.Shown == Choice.Target;

    private async void Choose(object sender, RoutedEventArgs e)
    {
        await _vm.Choose(Choice.Target);
        // Undo the toggle caused by the click.
        Show();
    }
}
