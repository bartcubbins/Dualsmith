// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using System.Windows.Input;

namespace Dualsmith.ViewModels;

/// <summary>Backup list shared by the software and hardware calibration.</summary>
public interface IBackupList : INotifyPropertyChanged
{
    IReadOnlyList<string> Backups { get; }
    int SelectedBackup { get; set; }
    ICommand Backup { get; }
    ICommand Restore { get; }

    /// <summary>Exports the selected backup.</summary>
    ICommand Export { get; }

    /// <summary>Imports a backup.</summary>
    ICommand Import { get; }
}
