// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;

namespace Dualsmith.ViewModels;

/// <summary>Update status and the button that installs a new version.</summary>
/// <param name="post">Runs an action on the UI thread.</param>
public sealed class UpdatesViewModel(Updates updates, UpdateInstall install, Action<Action> post) : ObservableObject
{
    public string State => updates.State switch
    {
        UpdateState.Asking => Loc.T("settings.UpdateIsAsked"),
        UpdateState.Newest => Loc.T("settings.UpdateIsNewest"),
        UpdateState.Failed => Loc.T("settings.UpdateFailed"),
        UpdateState.Newer => NewerIs,
        _ => Loc.T("settings.UpdateNotAsked"),
    };

    /// <summary>Where updates come from.</summary>
    public string Note => Loc.T(install.IsFromStore ? "settings.UpdatesNoteStore" : "settings.UpdatesNote");

    public bool CanCheck => updates.State != UpdateState.Asking;
    public bool HasNewer => updates.Newer != null;
    public string NewerIs => updates.Newer is { } version ? Loc.F("settings.UpdateIsThere", version) : "";

    /// <inheritdoc cref="Updates.Changes"/>
    public IReadOnlyList<AppRelease> Changes => updates.Changes;
    public bool HasChanges => Changes.Count > 0;

    /// <summary>Status of the newer version, or of the current one.</summary>
    public string More => install.Step switch
    {
        UpdateStep.Loading => Loc.T("settings.UpdateLoads"),
        UpdateStep.Installing => install.Installs,
        UpdateStep.Failed => install.Message,
        _ => Loc.F("settings.UpdateYouHave", Updates.Current)
    };

    public bool HasFailed => install.Step == UpdateStep.Failed;
    public bool IsBusy => install.IsBusy;
    public bool IsIdle => !IsBusy;

    /// <summary>
    /// If false, the user downloads the update manually. Also the fallback after a failed installation.
    /// </summary>
    public bool CanInstall => install.IsPossible && !HasFailed;

    /// <inheritdoc cref="UpdateInstall.Page"/>
    public Uri Page => install.Page;

    public string Action => Loc.T(CanInstall ? "settings.UpdateNow" : "settings.OpenTheDownload");

    public void CheckNow() => Task.Run(updates.FetchReleases);

    public void Install()
    {
        if (updates.Newer is { } version)
        {
            Task.Run(() => install.Install(version));
        }
    }

    /// <summary>Call when the page is shown. Updates outlive the page and would keep it alive.</summary>
    public void Follow()
    {
        updates.Changed += NotifyChanged;
        install.Changed += NotifyChanged;
        OnPropertyChanged("");
    }

    public void Detach()
    {
        updates.Changed -= NotifyChanged;
        install.Changed -= NotifyChanged;
    }

    private void NotifyChanged() => post(() => OnPropertyChanged(""));
}
