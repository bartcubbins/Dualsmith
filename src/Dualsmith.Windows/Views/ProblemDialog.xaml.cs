// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace Dualsmith.Views;

/// <summary>Shows the problem report. It is never sent automatically.</summary>
public sealed partial class ProblemDialog : ContentDialog
{
    public ProblemDialog(XamlRoot root, ElementTheme theme)
    {
        XamlRoot = root;
        RequestedTheme = theme;
        InitializeComponent();
        How.Text = Loc.T(Homepage.IsKnown ? "problem.HowGitHub" : "problem.How");
        GitHub.Visibility = Homepage.IsKnown ? Visibility.Visible : Visibility.Collapsed;
    }

    private string All =>
        ((Words.Text.Trim() is { Length: > 0 } words ? words + "\n\n" : "") + Report.Text).ReplaceLineEndings();

    private async void Collect(ContentDialog sender, ContentDialogOpenedEventArgs e)
    {
        try
        {
            Report.Text = await Task.Run(ProblemReport.Collect);
            Save.IsEnabled = Copy.IsEnabled = true;
        }
        catch (Exception ex)
        {
            ErrorLog.Once("Report", ex);
            Report.Text = ex.Message;
        }
    }

    private async void SaveToFile(object sender, RoutedEventArgs e)
    {
        try
        {
            var name = $"Dualsmith problem {DateTime.Now:yyyy-MM-dd}";
            if (await DataFile.PickSavePath(name, "problem.File", ".txt") is not { } path) return;

            await File.WriteAllTextAsync(path, All);
            Done.Text = Loc.T("calibration.TheFileIsSaved") + " " + path;
        }
        catch (Exception ex)
        {
            Done.Text = ex.Message;
        }
    }

    private void CopyAll(object sender, RoutedEventArgs e)
    {
        try
        {
            var data = new DataPackage();
            data.SetText(All);
            Clipboard.SetContent(data);
            // Keeps the data after the app has exited.
            Clipboard.Flush();
            Done.Text = Loc.T("problem.Copied");
        }
        catch (Exception ex)
        {
            // The clipboard is locked by another program.
            Done.Text = ex.Message;
        }
    }

    private async void OpenGitHub(object sender, RoutedEventArgs e) =>
        await Windows.System.Launcher.LaunchUriAsync(Homepage.Problems);
}
