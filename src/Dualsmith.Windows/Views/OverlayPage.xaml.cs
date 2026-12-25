// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.Overlay;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace Dualsmith.Views;

/// <summary>Settings of the OBS overlay and for streaming.</summary>
public sealed partial class OverlayPage : UserControl
{
    private OverlayViewModel Vm { get; }
    private RecordingViewModel Recording { get; }

    public OverlayPage() : this(AppServices.Overlay, AppServices.Settings.Settings) { }

    internal OverlayPage(IOverlayServer server, AppSettings app)
    {
        var settings = app.Overlay;
        Vm = new OverlayViewModel(
            server,
            settings,
            () => AppServices.Settings.Settings.OwnSkins,
            AppServices.Settings.Save,
            work => DispatcherQueue.Post(() => work()));
        Recording = new RecordingViewModel(
            AppPlatform.Current.Sound.Recorders, app, AppServices.Settings.Save);
        InitializeComponent();
        Unloaded += (_, _) => Vm.Dispose();
        Preview.Show(settings);
        // The preview has neither lights nor button colours.
        PreviewCard.Visibility = VisibleIf.Not(AppServices.Settings.Settings.SimpleMode);
        // Depends on the controller.
        var usual = AppServices.Selected is { } ctx ? AppServices.GetSkin(ctx) : PadSkin.All[0];
        Themes.Children.Add(new ThemeTile(Vm.Theme, OverlayTheme.AsInTheApp, "overlay.ThemeAsInTheApp", usual));

        foreach (var theme in Vm.Themes)
        {
            Themes.Children.Add(new ThemeTile(Vm.Theme, theme.Id, theme.Name, theme));
        }
    }

    private static Visibility IsOwn(OverlayHighlight highlight) => VisibleIf.Not(highlight != OverlayHighlight.Own);

    private void CopyAddress(object sender, RoutedEventArgs e)
    {
        var data = new DataPackage();
        data.SetText(Vm.Address);
        Clipboard.SetContent(data);
        // Keeps the data after the app has exited.
        Clipboard.Flush();
    }

    private async void OpenBrowser(object sender, RoutedEventArgs e) =>
        await Windows.System.Launcher.LaunchUriAsync(new Uri(Vm.Address));
}
