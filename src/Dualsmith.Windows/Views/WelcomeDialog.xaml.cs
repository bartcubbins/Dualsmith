// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>First-run wizard for the most important settings, regardless of how the app was installed.</summary>
public sealed partial class WelcomeDialog : ContentDialog
{
    private const int PadStep = 1;

    private bool _isAnotherLanguage;
    // Page to open afterwards.
    private string? _page;

    private SettingsViewModel Vm { get; }

    private WelcomeDialog(FrameworkElement at)
    {
        XamlRoot = at.XamlRoot;
        RequestedTheme = at.ActualTheme;
        Vm = SettingsPage.CreateViewModel(
            () => DispatcherQueue.Post(() =>
            {
                App.Window?.ApplyLanguage();
                _isAnotherLanguage = true;
                Hide();
            }),
            theme =>
            {
                App.Window?.ApplyTheme(theme);
                RequestedTheme = at.ActualTheme;
            });
        InitializeComponent();
        Icon.Source = MainWindow.Picture("Square150x150Logo.scale-200.png", 64);
        Updates.Visibility = Homepage.IsKnown ? Visibility.Visible : Visibility.Collapsed;
        if (AppServices.UpdateInstall.IsFromStore)
        {
            // The Store is checked too.
            Updates.Header = "settings.LooksForUpdates";
        }

        Show(0);
    }

    private void ShowStep(PipsPager sender, PipsPagerSelectedIndexChangedEventArgs e) => Show(sender.SelectedPageIndex);

    private void Show(int step)
    {
        for (var i = 0; i < Steps.Children.Count; i++)
        {
            Steps.Children[i].Visibility = i == step ? Visibility.Visible : Visibility.Collapsed;
        }

        PadPlace.Child = step == PadStep ? new WelcomePad() : null;
        Check.Visibility = AppServices.Selected == null ? Visibility.Collapsed : Visibility.Visible;
        // The second button stays on the right, even without the first one.
        PrimaryButtonText = step == 0 ? "" : Loc.T("app.Back");
        SecondaryButtonText = Loc.T(IsLast(step) ? "welcome.Start" : "calibration.Next");
    }

    private bool IsLast(int step) => step == Steps.Children.Count - 1;

    private void Continue(ContentDialog sender, ContentDialogButtonClickEventArgs e)
    {
        if (IsLast(Pips.SelectedPageIndex)) return;

        e.Cancel = true;
        Pips.SelectedPageIndex++;
    }

    private void GoBack(ContentDialog sender, ContentDialogButtonClickEventArgs e)
    {
        e.Cancel = true;
        Pips.SelectedPageIndex--;
    }

    private void ShowNoticeExample(object sender, RoutedEventArgs e) => App.Screens.Notices.Feed.ShowExample();

    private void OpenPage(object sender, RoutedEventArgs e)
    {
        _page = (string)((Button)sender).Tag;
        Hide();
    }

    // Imports settings from another computer or from before a reset. There is nothing to overwrite yet.
    private async void Import(object sender, RoutedEventArgs e)
    {
        try
        {
            if (await DataFile.PickFileToOpen() is not { } path) return;

            SettingsPage.ImportFile(SettingsFile.Read(path, AppServices.Settings.Settings));
        }
        catch (Exception ex)
        {
            Problem.ShowMessage(InfoBarSeverity.Error, ex.Message);
        }
    }

    /// <param name="over">Called when the dialog was closed.</param>
    public static async void Open(FrameworkElement at, Action over)
    {
        WelcomeDialog dialog;
        do
        {
            // Texts do not update automatically, so recreate the dialog in the selected language.
            dialog = new WelcomeDialog(at);
            await dialog.ShowAlone();
        }
        while (dialog._isAnotherLanguage);

        AppServices.Settings.Save();
        over();
        if (dialog._page is { } page)
        {
            App.Window?.Open(page);
        }
    }
}
