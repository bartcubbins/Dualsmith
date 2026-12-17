// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Windows.Input;
using Dualsmith.Core;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;

namespace Dualsmith.ViewModels;

public sealed partial class SoftwareCalibrationViewModel : IBackupList
{
    private readonly DeviceProfile? _profile;
    private readonly CalibrationBackups? _store;
    private readonly string _key = "";
    private List<CalibrationBackup> _backups = [];

    public Func<string, Task<string?>> PickSavePath { get; init; } = _ => Task.FromResult<string?>(null);
    public Func<Task<string?>> PickFileToOpen { get; init; } = () => Task.FromResult<string?>(null);

    public IReadOnlyList<string> Backups { get; private set => SetProperty(ref field, value); } = [];
    public int SelectedBackup { get; set => SetProperty(ref field, value); } = -1;

    /// <summary>Result of the last backup action.</summary>
    public string BackupMessage { get; private set => SetProperty(ref field, value); } = "";

    public ICommand Backup => field ??= new RelayCommand(() => Try(() =>
    {
        var before = _backups.Count;
        var made = CreateBackup();
        Reload(made);
        BackupMessage = Loc.F(
            _backups.Count > before ? "calibration.TheBackupIsMade" : "calibration.SuchABackupExists", made);
    }));

    public ICommand Restore => field ??= new RelayCommand(() => Try(RestoreSelected));
    public ICommand Export => field ??= new AsyncRelayCommand(ExportSelected);
    public ICommand Import => field ??= new AsyncRelayCommand(ImportFile);

    /// <param name="state">Returns the latest input.</param>
    /// <param name="key">Controller the backups belong to.</param>
    public SoftwareCalibrationViewModel(
        DeviceProfile p,
        Func<InputState> state,
        Action resetCircles,
        Action save,
        CalibrationBackups backups,
        string key) : this(p, state, resetCircles, save)
    {
        _profile = p;
        _store = backups;
        _key = key;
        Try(() => Reload());
    }

    private void Try(Action work)
    {
        try
        {
            work();
        }
        catch (Exception ex)
        {
            BackupMessage = Loc.T("calibration.ItDidntWork") + " " + ex.Message;
        }
    }

    private CalibrationBackup CreateBackup() =>
        _store!.Add(
            _key, new CalibrationBackup { CreatedAt = DateTime.Now, Software = SoftwareCalibration.From(_profile!) });

    partial void BackUpCurrent()
    {
        if (_store == null || !IsMeasured) return;
        Try(() => Reload(CreateBackup()));
    }

    // Select: backup to select, otherwise the newest one.
    private void Reload(CalibrationBackup? select = null)
    {
        _backups = _store?.Load(_key, software: true) ?? [];
        // A new list clears the selection in the control.
        SelectedBackup = -1;
        Backups = _backups.Select(b => b.ToString()).ToList();
        var found = _backups.FindIndex(b => select != null && CalibrationBackups.IsSame(b, select));
        SelectedBackup = found >= 0 ? found : _backups.Count - 1;
    }

    private void RestoreSelected()
    {
        if (SelectedBackup < 0) return;

        var backup = _backups[SelectedBackup];
        Cancel();
        BackUpCurrent();
        backup.Software!.ApplyTo(_profile!);
        Refresh();
        _resetCircles();
        Changed();
        Reload(backup);
        BackupMessage = Loc.F("calibration.TheBackupIsUsed", backup);
    }

    private async Task ExportSelected()
    {
        if (SelectedBackup < 0) return;

        var backup = _backups[SelectedBackup];
        if (await PickSavePath($"DualSense computer {backup.CreatedAt:yyyy-MM-dd}") is not { } path)
        {
            return;
        }

        Try(() =>
        {
            CalibrationBackups.Export(path, _key, backup);
            BackupMessage = Loc.T("calibration.TheFileIsSaved") + " " + path;
        });
    }

    private async Task ImportFile()
    {
        if (_store == null || await PickFileToOpen() is not { } path) return;

        Try(() =>
        {
            Reload(_store.Import(path, _key, true, out var foreign));
            BackupMessage = foreign
                ? Loc.T("calibration.TheFileIsFromAnotherController")
                    + " "
                    + Loc.T("calibration.EveryStickNeedsItsOwnValues")
                : Loc.T("calibration.TheFileIsInTheList") + " " + Loc.T("calibration.PressRestoreToUseIt");
        });
    }
}
