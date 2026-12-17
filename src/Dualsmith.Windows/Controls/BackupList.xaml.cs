// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>Calibration backups with their actions.</summary>
public sealed partial class BackupList : UserControl
{
    private IBackupList? _vm;

    public BackupList() => InitializeComponent();

    /// <summary>Call once.</summary>
    public void Show(IBackupList vm)
    {
        _vm = vm;
        Restore.Command = vm.Restore;
        Backup.Command = vm.Backup;
        Export.Command = vm.Export;
        Import.Command = vm.Import;
        Ui.Bind(vm, nameof(vm.Backups), () =>
        {
            List.ItemsSource = vm.Backups;
            Restore.Visibility = Export.Visibility = vm.Backups.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        });
        Ui.Bind(vm, nameof(vm.SelectedBackup), () => List.SelectedIndex = vm.SelectedBackup);
    }

    private void Choose(object sender, SelectionChangedEventArgs e)
    {
        if (_vm != null)
        {
            _vm.SelectedBackup = List.SelectedIndex;
        }
    }
}
