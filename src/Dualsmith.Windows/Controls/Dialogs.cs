// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>
/// Ensures that only one dialog is open. WinUI crashes on a second one, for example after a double click.
/// </summary>
public static class Dialogs
{
    public static bool IsOpen { get; private set; }

    /// <summary>Returns None if another dialog is already open.</summary>
    public static async Task<ContentDialogResult> ShowAlone(this ContentDialog dialog)
    {
        if (IsOpen) return ContentDialogResult.None;

        IsOpen = true;
        // Not applied automatically to derived classes.
        dialog.Style ??= Ui.Style("DefaultContentDialogStyle");

        try
        {
            return await dialog.ShowAsync();
        }
        finally
        {
            IsOpen = false;
        }
    }

    /// <summary>Asks for confirmation of an irreversible action.</summary>
    public static async Task<bool> Confirm(this FrameworkElement at, string title, string text, string ok)
    {
        var d = new ContentDialog
        {
            XamlRoot = at.XamlRoot,
            RequestedTheme = at.ActualTheme,
            Title = Loc.T(title),
            Content = Ui.Text(text),
            PrimaryButtonText = Loc.T(ok),
            CloseButtonText = Loc.T("calibration.Cancel"),
            DefaultButton = ContentDialogButton.Close,
        };
        return await d.ShowAlone() == ContentDialogResult.Primary;
    }

    /// <summary>
    /// Shows a message until it is closed. A closed InfoBar is collapsed, because it would still take up spacing.
    /// </summary>
    public static void ShowMessage(this InfoBar bar, InfoBarSeverity severity, string text)
    {
        static void Hide(InfoBar sender, InfoBarClosedEventArgs args) => sender.Visibility = Visibility.Collapsed;

        bar.Closed -= Hide;
        bar.Closed += Hide;
        bar.Severity = severity;
        bar.Message = text;
        bar.IsOpen = true;
        bar.Visibility = Visibility.Visible;
    }
}
