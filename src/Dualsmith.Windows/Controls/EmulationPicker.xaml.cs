// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Dualsmith.Controls;

/// <summary>Compact selection of the emulated controller. The emulation page has the full version.</summary>
public sealed partial class EmulationPicker : UserControl
{
    private readonly List<(ToggleButton Button, EmulationTarget Target)> _buttons = [];

    private EmulationViewModel Vm { get; }

    public EmulationPicker(EmulationViewModel vm)
    {
        Vm = vm;
        InitializeComponent();

        // An odd number: the first one, without emulation, takes a row of its own.
        EmulationChoice[] choices = [.. EmulationViewModel.Available];
        var first = choices.Length % 2;
        foreach (var choice in choices)
        {
            var b = (ToggleButton)Repeater.CreateElement((DataTemplate)Resources["Choice"], choice);
            if (choice.IsExperimental)
            {
                ToolTipService.SetToolTip(b, Loc.T("common.Experimental"));
            }

            var place = _buttons.Count == 0 ? 0 : _buttons.Count + first;
            if (place % 2 == 0)
            {
                Choices.RowDefinitions.Add(new RowDefinition());
            }

            Grid.SetColumn(b, place % 2);
            Grid.SetRow(b, place / 2);
            Grid.SetColumnSpan(b, _buttons.Count == 0 ? 1 + first : 1);
            _buttons.Add((b, choice.Target));
            Choices.Children.Add(b);
        }

        Ui.Bind(vm, nameof(vm.Running), Show);
        Ui.Bind(vm, nameof(vm.IsSwitching), () =>
        {
            Show();
            // Disabling the buttons would remove the focus.
            Choices.IsHitTestVisible = !vm.IsSwitching;
        });
    }

    /// <summary>Without emulation this is the controller itself.</summary>
    public static string GetName(EmulationTarget target) => AppServices.GetName(target);

    private void Show()
    {
        foreach (var (button, target) in _buttons)
        {
            button.IsChecked = Vm.Shown == target;
        }
    }

    private async void Choose(object sender, RoutedEventArgs e)
    {
        var target = _buttons.First(b => ReferenceEquals(b.Button, sender)).Target;
        if (Vm.Running != target)
        {
            await Vm.Choose(target);
        }

        // Undo the toggle caused by the click.
        Show();
    }
}
