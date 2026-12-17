// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>Imitates a calibration dialog inside a guide.</summary>
public sealed partial class GuideDialog : UserControl
{
    private readonly Action _goOn, _other;

    public GuideDialog(UIElement content, Action goOn, Action other)
    {
        _goOn = goOn;
        _other = other;
        InitializeComponent();
        Place.Child = content;
    }

    private void Continue(object sender, RoutedEventArgs e) => _goOn();

    private void DoOther(object sender, RoutedEventArgs e) => _other();

    /// <summary>Buttons without text are hidden and the others share the space.</summary>
    /// <param name="isMain">The first button can also be triggered with the controller.</param>
    public void ShowButtons(string main, string second, string leave, bool isEnabled, bool isMain)
    {
        Buttons.ColumnDefinitions.Clear();
        foreach (var (button, text) in new[] { (Leave, leave), (Second, second), (Main, main) })
        {
            button.Visibility = VisibleIf.Filled(text);
            if (text == "") continue;

            button.Content = text;
            Grid.SetColumn(button, Buttons.ColumnDefinitions.Count);
            Buttons.ColumnDefinitions.Add(new ColumnDefinition());
        }

        Main.IsEnabled = isEnabled;
        Main.Style = Ui.ButtonStyle(isMain);
    }
}
