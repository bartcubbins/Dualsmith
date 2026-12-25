// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Settings;

namespace Dualsmith.ViewModels;

/// <summary>Whether recordings and streams contain the haptics of games.</summary>
public sealed class RecordingViewModel : ObservableObject
{
    private readonly IRecorders? _recorders;

    public Setting<bool> MuteHaptics { get; }

    public bool IsSupported => _recorders != null;

    /// <summary>Why something is not muted, empty if there is no reason.</summary>
    public string Problem =>
        MuteHaptics.Value && _recorders?.Problem is { Length: > 0 } problem ? Loc.T(problem) : "";

    public RecordingViewModel(IRecorders? recorders, AppSettings settings, Action save)
    {
        _recorders = recorders;
        MuteHaptics = new(() => settings.MuteHapticsInRecordings, v => settings.MuteHapticsInRecordings = v, () =>
        {
            save();
            OnPropertyChanged(nameof(Problem));
        });
    }
}
