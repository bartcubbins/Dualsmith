// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Dualsmith.Platform;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

public sealed partial class SettingsPage : UserControl
{
    // Preserved while the app runs.
    private static int _tab;
    private readonly bool _isShow;

    private SettingsViewModel Vm { get; }
    private UpdatesViewModel News { get; }
    private bool ShowsUpdates { get; } = Homepage.IsKnown;
    private string Folder { get; } = AppServices.Settings.Folder;

    /// <param name="isShow">Shown in a guide, so the selected tab is not remembered.</param>
    public SettingsPage(bool isShow = false)
    {
        _isShow = isShow;
        // The page is about to be replaced, so let the list finish its event first.
        Vm = CreateViewModel(
            () => DispatcherQueue.Post(() => App.Window?.ApplyLanguage()),
            theme => App.Window?.ApplyTheme(theme));
        News = new UpdatesViewModel(
            AppServices.Updates, AppServices.UpdateInstall, work => DispatcherQueue.Post(() => work()));
        InitializeComponent();
        Sections.Chosen = isShow ? 0 : _tab;
        Loaded += (_, _) => News.Follow();
        Unloaded += (_, _) => News.Detach();
        FollowDemoPads();
    }

    // Only rebuilds the list when a controller is added or removed, not while a slider is moved.
    private void FollowDemoPads()
    {
        var shown = -1;
        Ui.Bind(Vm, "", () =>
        {
            var pads = Vm.OwnDemoPads;
            if (pads.Length == shown) return;

            shown = pads.Length;
            Repeater.SetItems(OwnDemoPads, pads);
            OwnDemoPads.Visibility = VisibleIf.Not(shown == 0);
        });
    }

    private void RemoveDemoPad(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is DemoPadRow row)
        {
            Vm.RemoveDemoPad(row.Index);
        }
    }

    private void Remember(int tab) => _tab = _isShow ? _tab : tab;

    /// <summary>Shared by this page and the first-run wizard.</summary>
    internal static SettingsViewModel CreateViewModel(Action applyLanguage, Action<string> applyTheme) => new(
        AppServices.Settings.Settings,
        AppServices.Settings.Save,
        applyLanguage,
        applyTheme,
        () => App.Window?.ApplyBackdrop(),
        () => App.Window?.DrawItems(),
        () => App.Window?.ApplySimpleMode(),
        () => Task.Run(AppServices.ShowDemoPads));

    private void OpenFolder(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(Folder) { UseShellExecute = true });

    private void ShowNoticeExample(object sender, RoutedEventArgs e) => App.Screens.Notices.Feed.ShowExample();

    private bool HasNotificationSettings { get; } = DesktopSettings.Notifications != null;

    private void OpenNotifications(object sender, RoutedEventArgs e) => DesktopSettings.Notifications?.Open();

    private async void OpenProblem(object sender, RoutedEventArgs e) =>
        await new ProblemDialog(XamlRoot!, ActualTheme).ShowAlone();

    private async void OpenAbout(object sender, RoutedEventArgs e) =>
        await new AboutDialog(XamlRoot!, ActualTheme).ShowAlone();

    private async void OpenChanges(object sender, RoutedEventArgs e) =>
        await new ChangesDialog(News.Changes) { XamlRoot = XamlRoot, RequestedTheme = ActualTheme }.ShowAlone();

    private async void InstallUpdate(object sender, RoutedEventArgs e)
    {
        if (News.CanInstall)
        {
            News.Install();
        }
        else
        {
            await Windows.System.Launcher.LaunchUriAsync(News.Page);
        }
    }

    private async void Export(object sender, RoutedEventArgs e)
    {
        try
        {
            if (await DataFile.PickSavePath(
                $"Dualsmith {DateTime.Now:yyyy-MM-dd}", "settings.SettingsFile") is not { } path)
            {
                return;
            }

            SettingsFile.Export(path, AppServices.Settings.Settings, AppServices.Icons);
            Done.ShowMessage(InfoBarSeverity.Success, Loc.T("calibration.TheFileIsSaved") + " " + path);
        }
        catch (Exception ex)
        {
            Done.ShowMessage(InfoBarSeverity.Error, ex.Message);
        }
    }

    private async void Import(object sender, RoutedEventArgs e)
    {
        try
        {
            if (await DataFile.PickFileToOpen() is not { } path) return;

            var file = SettingsFile.Read(path, AppServices.Settings.Settings);
            if (!await this.Confirm(
                "settings.ImportQuestion", Loc.F("settings.ImportText", file.SavedAt), "settings.Replace"))
            {
                return;
            }

            ImportFile(file);
        }
        catch (Exception ex)
        {
            Done.ShowMessage(InfoBarSeverity.Error, ex.Message);
        }
    }

    /// <summary>Restarts the app with the settings from a file.</summary>
    internal static void ImportFile(SettingsFile file)
    {
        file.WritePictures(AppServices.Icons);
        AppServices.Settings.Replace(file.Settings);
        App.Restart();
    }

    private async void Reset(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!await this.Confirm("settings.ResetQuestion", "settings.ResetText", "settings.Reset"))
            {
                return;
            }

            AppServices.Settings.Replace(null);
            AppPlatform.Current.StartsWithSystem = false;
            App.Restart();
        }
        catch (Exception ex)
        {
            Done.ShowMessage(InfoBarSeverity.Error, ex.Message);
        }
    }
}
