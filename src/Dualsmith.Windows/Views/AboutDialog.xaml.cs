// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>Version, credits, trademarks and licences.</summary>
public sealed partial class AboutDialog : ContentDialog
{
    public AboutDialog(XamlRoot root, ElementTheme theme)
    {
        XamlRoot = root;
        RequestedTheme = theme;
        InitializeComponent();
    }

    private void GoBack(ContentDialog sender, ContentDialogButtonClickEventArgs e)
    {
        // Return to the first page instead of closing.
        e.Cancel = true;
        Show(licenses: false);
    }

    private void OpenLicenses(object sender, RoutedEventArgs e)
    {
        if (Sections.Children.Count == 1)
        {
            ReadLicenses();
        }

        Show(licenses: true);
    }

    private void Show(bool licenses)
    {
        PrimaryButtonText = licenses ? Loc.T("app.Back") : "";
        About.Visibility = licenses ? Visibility.Collapsed : Visibility.Visible;
        Others.Visibility = licenses ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ReadLicenses()
    {
        try
        {
            foreach (var section in Licenses.ReadAll(Licenses.Folder).Prepend(Licenses.ReadOwn()))
            {
                Sections.Children.Add(new LicenseSection(section));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Sections.Children.Add(new TextBlock { Text = ex.Message, TextWrapping = TextWrapping.Wrap });
        }
    }
}
