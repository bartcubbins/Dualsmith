// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>Changes the lighting of the 3D model. Hidden in simple mode, which shows a static picture.</summary>
public sealed partial class SceneButton : Button
{
    private readonly SceneViewModel _vm = new(AppServices.Settings.Settings, AppServices.Settings.Save);

    public SceneButton()
    {
        InitializeComponent();
        Visibility = AppServices.Settings.Settings.SimpleMode ? Visibility.Collapsed : Visibility.Visible;

        var menu = new MenuFlyout();
        foreach (var (id, name) in SceneViewModel.Scenes)
        {
            var item = new MenuFlyoutItem
            {
                Text = Loc.T(name),
                Command = new RelayCommand(() => _vm.Chosen.Value = id)
            };
            menu.Opening += (_, _) => item.Icon = id == _vm.Chosen.Value ? Ui.Icon("\uE73E") : null;
            menu.Items.Add(item);
        }

        Flyout = menu;
    }
}
