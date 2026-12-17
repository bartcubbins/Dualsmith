// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Windows.Input;
using Dualsmith.Core;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;

namespace Dualsmith.ViewModels;

public enum StatusKind { Info, Success, Warning, Error }

public sealed record Status(StatusKind Kind, string Title, string Message);

/// <summary>
/// Steps of the hardware calibration. For Failed, the reason is in <see cref="HardwareCalibrationViewModel.Status"/>.
/// </summary>
public enum HardwareStage { Idle, Preparing, Center, Range, Check, Write, Saved, Failed }

/// <summary>Hardware calibration: step-by-step guidance, permanent save and backups.</summary>
public sealed class HardwareCalibrationViewModel : ObservableObject, IBackupList
{
    private static readonly (int X, int Y, string Name)[] Corners =
        [
            (-1, -1, "calibration.UpAndLeft"), (1, -1, "calibration.UpAndRight"), (-1, 1, "calibration.DownAndLeft"),
            (1, 1, "calibration.DownAndRight")
        ];

    // The index of a value for the left stick. The right stick is two places further.
    private static readonly (string Name, int Place)[] OneStick =
        [("calibration.CenterX", 8), ("calibration.CenterY", 9), ("←", 0), ("→", 4), ("↑", 1), ("↓", 5)];

    private enum Measuring { Nothing, Center, Range }

    private readonly HardwareCalibration _hw;
    private readonly CalibrationBackups _store;
    private readonly string _key;
    private readonly Action _resetCircles;
    private readonly Action<int> _sleep;
    private List<CalibrationBackup> _backups = [];
    private bool _ready, _busy, _closed, _withRange;
    // Calibration started in the controller but not finished yet.
    private Measuring _measuring;
    // State before the first step.
    private CalibrationBackup? _undo;
    private readonly Lock _feeding = new();

    /// <summary>Asks for confirmation before saving permanently: title, text, button label.</summary>
    public Func<string, string, string, Task<bool>> Confirm { get; init; } = (_, _, _) => Task.FromResult(false);

    /// <summary>File pickers: takes the suggested name to save, returns null if cancelled.</summary>
    public Func<string, Task<string?>> PickSavePath { get; init; } = _ => Task.FromResult<string?>(null);
    public Func<Task<string?>> PickFileToOpen { get; init; } = () => Task.FromResult<string?>(null);

    public Status Status { get; private set =>
        SetProperty(ref field, value); } = new(StatusKind.Info, Loc.T("calibration.CheckingTheController"), "");

    public HardwareStage Stage { get; private set; }
    public bool IsBusy => _busy;
    public bool CanStart => _ready && !_busy && Stage == HardwareStage.Idle;

    /// <summary>Current corner, 0..3.</summary>
    public int Corner { get; private set; }
    public string CornerName => Corners[Corner].Name;

    public CornerWatch LeftCorner { get; } = new();
    public CornerWatch RightCorner { get; } = new();

    /// <summary>Edge reached in this step.</summary>
    public CircularityMeter LeftEdge { get; } = new();
    public CircularityMeter RightEdge { get; } = new();

    /// <summary>
    /// The user has completed the step. The controller measures by itself, so this is only an estimate from the input.
    /// </summary>
    public bool IsStepDone => Stage switch
    {
        HardwareStage.Center => LeftCorner.Stage == CornerStage.Done && RightCorner.Stage == CornerStage.Done,
        HardwareStage.Range => SoftwareCalibrationViewModel.GetCoverage(LeftEdge) >= 1
            && SoftwareCalibrationViewModel.GetCoverage(RightEdge) >= 1,
        _ => true,
    };

    /// <summary>The next step can start automatically. Never from the check on, as writing must be confirmed.</summary>
    public bool AdvancesAutomatically =>
        !_busy
            && Stage is HardwareStage.Center or HardwareStage.Range
            && IsStepDone
            && (Stage == HardwareStage.Center || _released);

    private volatile bool _released;

    /// <summary>Values stored in the controller for each stick.</summary>
    public (string Name, string Value)[] LeftValues { get; private set => SetProperty(ref field, value); } = [];
    public (string Name, string Value)[] RightValues { get; private set => SetProperty(ref field, value); } = [];
    public IReadOnlyList<string> Backups { get; private set => SetProperty(ref field, value); } = [];
    public int SelectedBackup { get; set => SetProperty(ref field, value); } = -1;

    public AsyncRelayCommand SaveCommand { get; }
    public AsyncRelayCommand RestoreCommand { get; }
    public AsyncRelayCommand BackupCommand { get; }
    public AsyncRelayCommand ExportCommand { get; }
    public AsyncRelayCommand ImportCommand { get; }

    ICommand IBackupList.Backup => BackupCommand;
    ICommand IBackupList.Restore => RestoreCommand;
    ICommand IBackupList.Export => ExportCommand;
    ICommand IBackupList.Import => ImportCommand;

    /// <param name="key">Controller the backups belong to.</param>
    /// <param name="resetCircles">Clears the measured circles, which belong to the previous calibration.</param>
    public HardwareCalibrationViewModel(
        HardwareCalibration hw, CalibrationBackups backups, string key, Action resetCircles, Action<int>? sleep = null)
    {
        _hw = hw;
        _store = backups;
        _key = key;
        _resetCircles = resetCircles;
        _sleep = sleep ?? Thread.Sleep;
        SaveCommand = new AsyncRelayCommand(Save, () => CanStart);
        RestoreCommand = new AsyncRelayCommand(Restore, () => CanStart);
        BackupCommand = new AsyncRelayCommand(BackupNow, () => CanStart);
        ExportCommand = new AsyncRelayCommand(Export, () => CanStart);
        ImportCommand = new AsyncRelayCommand(Import, () => CanStart);
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(CanStart));
        foreach (var c in new[] { SaveCommand, RestoreCommand, BackupCommand, ExportCommand, ImportCommand })
        {
            c.NotifyCanExecuteChanged();
        }
    }

    private void Show(StatusKind kind, string title, string message = "") =>
        Status = new(kind, Loc.T(title), Loc.T(message));

    // Runs controller commands off the UI thread and reports errors in the status.
    private async Task<bool> Run(Action work)
    {
        if (_closed || _busy) return false;

        _busy = true;
        Changed();

        try
        {
            await Task.Run(work);
            return !_closed;
        }
        catch (Exception ex)
        {
            if (_closed) return false;

            if (Stage != HardwareStage.Idle)
            {
                Stage = HardwareStage.Failed;
            }

            Show(
                StatusKind.Error,
                "calibration.ItDidntWork",
                ex.Message + " " + Loc.T("calibration.NothingNewWasWrittenToThe"));
            return false;
        }
        finally
        {
            _busy = false;
            if (!_closed)
            {
                Changed();
            }
        }
    }

    /// <summary>Checks whether this controller can be calibrated. Commands are disabled until then.</summary>
    public async Task Check(Func<HardwareCalibration, string?> blockReason)
    {
        string? reason = null;
        if (!await Run(() => reason = blockReason(_hw))) return;

        if (reason != null)
        {
            Show(StatusKind.Warning, "calibration.WritingToTheControllerIsUnavailable", reason);
            return;
        }

        _ready = true;
        Show(StatusKind.Success, "calibration.TheControllerIsReadyForCalibration");
        await ReadValues();
    }

    // Select: backup to select, otherwise the original one.
    private async Task ReadValues(CalibrationBackup? select = null)
    {
        ushort[]? v = null;
        if (!await Run(() => v = _hw.ReadFineTune()) || v == null) return;

        (string, string)[] Of(int stick) => [.. OneStick.Select(x => (x.Name, v[x.Place + stick].ToString()))];

        LeftValues = Of(0);
        RightValues = Of(2);

        try
        {
            _backups = _store.Load(_key);
        }
        catch (Exception ex)
        {
            Show(StatusKind.Warning, "calibration.CouldNotReadTheBackups", ex.Message);
            return;
        }

        // A new list clears the selection in the control.
        SelectedBackup = -1;
        Backups = _backups.Select((b, i) => i == 0 ? Loc.F("calibration.Original", b) : b.ToString()).ToList();
        SelectedBackup = _backups.Count > 0
            ? Math.Max(0, _backups.FindIndex(b => select != null && CalibrationBackups.IsSame(b, select)))
            : -1;
    }

    // Must succeed before anything is written to the controller.
    private CalibrationBackup Backup() =>
        _store.Add(
            _key, _hw.ReadFineTune() ?? throw new CalibrationException("calibration.CouldNotMakeABackupCalibration"));

    /// <summary>
    /// Called on the input thread for every report. Only used to show progress, the controller measures by itself.
    /// </summary>
    public void Feed(InputState s)
    {
        if (Stage == HardwareStage.Idle) return;

        _released = SoftwareCalibrationViewModel.AreReleased(s);
        var l = StickProcessor.Normalize(s.LeftX, s.LeftY);
        var r = StickProcessor.Normalize(s.RightX, s.RightY);
        using var hold = _feeding.EnterScope();

        if (Stage == HardwareStage.Center)
        {
            LeftCorner.Feed(l.x, l.y);
            RightCorner.Feed(r.x, r.y);
        }
        else if (Stage is HardwareStage.Range or HardwareStage.Check)
        {
            LeftEdge.Feed(l.x, l.y);
            RightEdge.Feed(r.x, r.y);
        }
    }

    private void EnterStage(HardwareStage stage, int corner = 0)
    {
        using var hold = _feeding.EnterScope();
        LeftCorner.Begin(Corners[corner].X, Corners[corner].Y, corner == 0);
        RightCorner.Begin(Corners[corner].X, Corners[corner].Y, corner == 0);
        LeftEdge.Reset();
        RightEdge.Reset();
        Stage = stage;
        Corner = corner;
    }

    /// <summary>Starts from the first step, also when repeating after the check.</summary>
    public async Task Start(bool center = true, bool range = true)
    {
        if (!CanStart && Stage != HardwareStage.Check) return;

        _withRange = range;
        if (Stage == HardwareStage.Idle)
        {
            _undo = null;
        }

        // From here on errors lead to Failed.
        Stage = HardwareStage.Preparing;
        if (!await Run(() => _undo ??= Backup())) return;

        if (center)
        {
            await StartCenter();
        }
        else
        {
            await StartRange();
        }
    }

    private async Task StartCenter()
    {
        if (await Run(() =>
            {
                _measuring = Measuring.Center;
                _hw.CenterBegin();
            }))
        {
            EnterStage(HardwareStage.Center);
        }
    }

    private async Task StartRange()
    {
        if (await Run(() =>
            {
                _measuring = Measuring.Range;
                _hw.RangeBegin();
            }))
        {
            EnterStage(HardwareStage.Range);
        }
    }

    /// <summary>Completes the current step.</summary>
    public async Task Continue()
    {
        if (_busy) return;

        switch (Stage)
        {
            case HardwareStage.Center:
                var last = Corner == Corners.Length - 1;
                if (!await Run(() =>
                    {
                        _sleep(150);
                        _hw.CenterSample();
                        if (!last) return;

                        _sleep(500);
                        End();
                    }))
                {
                    return;
                }

                if (last)
                {
                    await ContinueAfterCenter();
                }
                else
                {
                    EnterStage(HardwareStage.Center, Corner + 1);
                }

                break;
            case HardwareStage.Range:
                if (await Run(End))
                {
                    await ShowResult();
                }

                break;
            case HardwareStage.Check:
                EnterStage(HardwareStage.Write);
                break;
            case HardwareStage.Write:
                if (!await Run(_hw.SavePermanently)) return;

                _undo = null;
                EnterStage(HardwareStage.Saved);
                await ReadValues();
                break;
        }
    }

    /// <summary>Shortcut for the four corners: the sticks stay where they are.</summary>
    public async Task QuickCenter()
    {
        if (_busy || Stage != HardwareStage.Center || Corner != 0) return;

        if (await Run(() =>
            {
                for (var i = 0; i < 5; i++)
                {
                    _sleep(100);
                    _hw.CenterSample();
                }

                End();
            }))
        {
            await ContinueAfterCenter();
        }
    }

    private Task ContinueAfterCenter() => _withRange ? StartRange() : ShowResult();

    private async Task ShowResult()
    {
        _resetCircles();
        await ReadValues();

        if (Stage != HardwareStage.Failed)
        {
            EnterStage(HardwareStage.Check);
        }
    }

    // Stops the measurement, so that the controller leaves calibration mode.
    private void End()
    {
        var what = _measuring;
        _measuring = Measuring.Nothing;

        if (what == Measuring.Center)
        {
            _hw.CenterEnd();
        }
        else if (what == Measuring.Range)
        {
            _hw.RangeEnd();
        }
    }

    /// <summary>Restores the values from before the first step.</summary>
    public async Task Undo()
    {
        while (_busy)
        {
            await Task.Delay(20);
        }

        var undo = _undo;
        _undo = null;
        var failed = Stage == HardwareStage.Failed;
        Stage = HardwareStage.Idle;
        Changed();
        if (_closed || undo == null) return;

        if (!await Run(() =>
            {
                try
                {
                    End();
                }
                finally
                {
                    _hw.WriteFineTune(undo.Values);
                }
            }))
        {
            return;
        }

        _resetCircles();
        await ReadValues();

        if (!failed)
        {
            Show(StatusKind.Info, "calibration.EverythingIsAsBefore");
        }
    }

    /// <summary>
    /// Closes after the check and keeps the new values, which are lost when the controller turns off unless saved.
    /// </summary>
    public void ConfirmSave()
    {
        if (Stage == HardwareStage.Saved)
        {
            Show(StatusKind.Success, "calibration.CalibrationIsSavedInTheController");
        }
        else
        {
            Show(StatusKind.Info, "calibration.WorksUntilItIsOff", "calibration.ToKeepItPressSavePermanently");
        }

        _undo = null;
        Stage = HardwareStage.Idle;
        Changed();
    }

    private async Task Save()
    {
        if (!await Confirm("calibration.WriteTheCalibrationIntoTheControllers",
                "calibration.TheCurrentValuesWillBecomePermanent", "calibration.Write"))
        {
            return;
        }

        if (_closed) return;

        Show(StatusKind.Info, "calibration.WritingDontUnplugTheCable");
        if (!await Run(_hw.SavePermanently)) return;

        Show(StatusKind.Success, "calibration.CalibrationIsSavedInTheController");
        await ReadValues();
    }

    private async Task Restore()
    {
        if (SelectedBackup < 0) return;

        var backup = _backups[SelectedBackup];
        if (!await Run(() => { Backup(); _hw.WriteFineTune(backup.Values); })) return;

        _resetCircles();
        Show(
            StatusKind.Success,
            Loc.F("calibration.LoadedTheBackupFromTemporarily", backup),
            "calibration.ToKeepItPressSavePermanently");
        await ReadValues();
    }

    private async Task BackupNow()
    {
        var before = _backups.Count;
        CalibrationBackup? made = null;
        if (!await Run(() => made = Backup())) return;

        await ReadValues(made);
        Show(
            StatusKind.Success,
            _backups.Count > before
                ? Loc.F("calibration.TheBackupIsMade", made!)
                : Loc.F("calibration.SuchABackupExists", made!));
    }

    private async Task Export()
    {
        if (SelectedBackup < 0) return;

        var backup = _backups[SelectedBackup];
        if (await PickSavePath($"DualSense controller {backup.CreatedAt:yyyy-MM-dd}") is not { } path || _closed)
        {
            return;
        }

        if (await Run(() => CalibrationBackups.Export(path, _key, backup)))
        {
            Show(StatusKind.Success, "calibration.TheFileIsSaved", path);
        }
    }

    private async Task Import()
    {
        if (await PickFileToOpen() is not { } path || _closed) return;

        CalibrationBackup? added = null;
        var foreign = false;
        if (!await Run(() => added = _store.Import(path, _key, false, out foreign))) return;

        await ReadValues(added);
        if (foreign)
        {
            Show(
                StatusKind.Warning,
                "calibration.TheFileIsFromAnotherController",
                "calibration.EveryStickNeedsItsOwnValues");
        }
        else
        {
            Show(StatusKind.Success, "calibration.TheFileIsInTheList", "calibration.PressRestoreToUseIt");
        }
    }

    /// <summary>
    /// Called when the page is closed or the controller changes: ends the current step and restores the old values.
    /// </summary>
    public Task Close()
    {
        if (_closed) return Task.CompletedTask;

        _closed = true;
        var undo = Stage == HardwareStage.Write ? null : _undo;
        if (_measuring == Measuring.Nothing && undo == null) return Task.CompletedTask;

        return Task.Run(() =>
        {
            try
            {
                End();
                if (undo != null)
                {
                    _hw.WriteFineTune(undo.Values);
                }
            }
            catch
            {
                // Most likely disconnected, which resets the controller anyway.
            }
        });
    }
}
