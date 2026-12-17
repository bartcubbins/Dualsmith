// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith;

// The controller above the menu and the elements next to the page title.
public sealed partial class MainWindow
{
    /// <summary>The pane already shows name and battery, so the pages do not need to.</summary>
    public bool PaneShowsPad => !Nav.IsLoaded || Nav.DisplayMode == NavigationViewDisplayMode.Expanded;

    private void Nav_DisplayModeChanged(NavigationView sender, NavigationViewDisplayModeChangedEventArgs args) =>
        ShowPane();

    private void Nav_PaneOpening(NavigationView sender, object args) => PadCard.Visibility = Visibility.Visible;

    private void Nav_PaneClosing(NavigationView sender, NavigationViewPaneClosingEventArgs args) =>
        PadCard.Visibility = Visibility.Collapsed;

    private void ShowPane()
    {
        Nav.IsPaneToggleButtonVisible = !PaneShowsPad;
        if (PaneShowsPad)
        {
            Nav.IsPaneOpen = true;
        }

        PadCard.Visibility = Nav.IsPaneOpen ? Visibility.Visible : Visibility.Collapsed;
    }

    private string _padPicture = "";

    private void ShowSkin(PadSkin skin)
    {
        var picture = PadStills.Find(skin);
        if (picture == _padPicture) return;

        _padPicture = picture;
        // Only a black controller needs it in the dark theme. Behind the others it would look like a stain.
        PadBacklight.Visibility = skin.IsDark ? Visibility.Visible : Visibility.Collapsed;
        PadImage.Source = Picture(picture, (int)PadImage.Width);
    }

    private void ShowPad(DeviceContext? ctx)
    {
        ShowSkin(ctx == null ? PadSkin.All[0] : AppServices.GetSkin(ctx));
        PadImage.Opacity = ctx == null ? 0.4 : 1;

        var name = ctx == null ? Loc.T("common.NoControllerConnected") : AppServices.GetPlainName(ctx.Device);
        if (PadName.Text != name)
        {
            PadName.Text = name;
        }

        PadButton.IsEnabled = ctx != null;
        PadState.Visibility = ctx == null ? Visibility.Collapsed : Visibility.Visible;
        PadOff.Visibility = ctx is { Device.IsBluetooth: true } ? Visibility.Visible : Visibility.Collapsed;
        var both = ctx != null && AppServices.Devices.SpareBluetooth(ctx.Device) != null;
        PadBoth.Visibility = both ? Visibility.Visible : Visibility.Collapsed;
        PadConnection.Visibility = both ? Visibility.Collapsed : Visibility.Visible;
        if (ctx == null) return;

        PadConnection.Glyph = ctx.Device.IsBluetooth ? "\uE702" : "\uE88E";
        PadLink.Quality = ctx.Device.Link;
        var s = ctx.Device.State;
        PadBatterySign.Visibility = s.IsFullReport ? Visibility.Visible : Visibility.Collapsed;
        PadBatterySign.Look = Battery.GetLook(s);
        ToolTipService.SetToolTip(PadBatterySign, s.IsFullReport ? Battery.Text(s) : null);
        PadBattery.Text = s.IsFullReport ? Battery.ShortText(s)
            : both ? ""
            : ctx.Device.IsBluetooth ? "Bluetooth"
            : "USB";
    }

    private void PadButton_Click(object sender, RoutedEventArgs e) => Open("info");

    private void PadOff_Click(object sender, RoutedEventArgs e)
    {
        if (AppServices.Selected is { } ctx)
        {
            Task.Run(ctx.Device.DisconnectBluetooth);
        }
    }

    private DeviceContext? _padShown;

    // Selects the profile shown on the page: the active one, or a draft of another one.
    private void ChooseProfile()
    {
        var pad = AppServices.Selected;
        if (_padShown != null && _padShown != pad)
        {
            _padShown.Draft = null;
            if (pad != null)
            {
                // Profiles belong to a controller.
                _history.Choose(null);
            }
        }

        _padShown = pad;
        if (pad == null) return;

        var id = _history.Now.Profile;
        if (id is not (null or "") && GameProfiles.Find(pad.Profile, id) == null)
        {
            id = null;
        }

        _history.Choose(id);
        pad.Draft = id == null || id == pad.Profile.ActiveGame || !PageHistory.SetsUpProfile(_history.Now.Page)
            ? null
            : new ProfileDraft(pad.Profile, id, AppServices.Settings.Save);
        ShowEditing();
    }

    internal static string GetName(DeviceProfile p, string id) =>
        GameProfiles.Find(p, id)?.Name ?? Loc.T("games.Usual");

    private void ShowEditing()
    {
        var pad = AppServices.Selected;
        EditHost.Children.Clear();
        EditHost.Visibility = Visibility.Collapsed;

        if (pad == null || _history.Now.Profile is not { } id || !PageHistory.SetsUpProfile(_history.Now.Page))
        {
            return;
        }

        EditHost.Children.Add(new ProfileBar(pad.Profile, id, TurnOn, () => Open("games", id)));
        EditHost.Visibility = Visibility.Visible;
    }

    private async void TurnOn()
    {
        if (_changingGame || AppServices.Selected is not { Draft: { } draft } pad) return;

        _changingGame = true;
        try
        {
            await pad.Control.SwitchGame(draft.Id);
        }
        finally
        {
            _changingGame = false;
        }

        if (pad == AppServices.Selected && pad.Draft != null)
        {
            ShowPage();
        }
    }

    private List<(DualSenseDevice Device, string Name)> _shown = [];
    private bool _updating;

    private void RefreshDevices()
    {
        var devices = AppServices.NamedDevices();
        var selected = AppServices.Devices.Selected;
        _updating = true;

        if (!devices.SequenceEqual(_shown))
        {
            _shown = devices;
            DeviceBox.ItemsSource = devices.Select(d => d.Name).ToList();
        }

        DeviceBox.SelectedIndex = selected == null ? -1 : devices.FindIndex(d => d.Device == selected);
        // Not needed for a single controller, and the home page shows them itself.
        FindDevice.Visibility = DeviceBox.Visibility = devices.Count > 1 && !_isHome
            ? Visibility.Visible
            : Visibility.Collapsed;

        if (!_inTray && _padShown != AppServices.Selected)
        {
            ChooseProfile();
        }

        ShowGames();
        _updating = false;

        var spare = AppServices.Devices.SpareBluetooth(selected);
        BluetoothOff.Visibility = spare != null ? Visibility.Visible : Visibility.Collapsed;
        BluetoothOff.IsEnabled = spare != _leaving;

        ShowPad(AppServices.Selected);
        var s = selected?.State;
        BatteryPill.Visibility = s is { IsFullReport: true } && !_isHome && !PaneShowsPad
            ? Visibility.Visible
            : Visibility.Collapsed;
        if (s is not { IsFullReport: true }) return;

        BatteryText.Text = Battery.Text(s);
        BatterySign.Look = Battery.GetLook(s);
    }

    private (string Id, string Name)[] _shownGames = [];
    private bool _changingGame;

    // On pages with settings the list selects the profile to edit. The active profile is selected on the home page.
    private void ShowGames()
    {
        var setsUp = PageHistory.SetsUpProfile(_history.Now.Page);
        var profile = AppServices.Selected?.Profile;
        GameBox.Visibility = setsUp && profile is { Games.Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        if (!setsUp || profile == null || _changingGame) return;

        string Name(string id, string name) => id == profile.ActiveGame ? Loc.F("games.NameNow", name) : name;

        (string, string)[] games =
        [
            ("", Name("", Loc.T("games.Usual"))),
            .. profile.Games.Select(g => (g.Id, Name(g.Id, g.Name)))
        ];
        if (!games.SequenceEqual(_shownGames))
        {
            _shownGames = games;
            GameBox.ItemsSource = _shownGames.Select(g => g.Name).ToList();
        }

        GameBox.SelectedIndex = Array.FindIndex(
            _shownGames, g => g.Id == (AppServices.Selected?.Draft?.Id ?? profile.ActiveGame));
    }

    private void GameBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updating || _changingGame || GameBox.SelectedIndex < 0 || AppServices.Selected is not { } ctx)
        {
            return;
        }

        var id = _shownGames[GameBox.SelectedIndex].Id;
        if (id == (ctx.Draft?.Id ?? ctx.Profile.ActiveGame)) return;

        _history.Choose(id);
        ShowPage();
    }

    private void Header_SizeChanged(object sender, SizeChangedEventArgs e) => ArrangeHeader();

    // Moves the lists below the title if there is not enough space next to it.
    private void ArrangeHeader()
    {
        if (Header.ActualWidth == 0) return;

        PageTitle.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        var title = PageTitle.DesiredSize.Width;
        PageTitle.InvalidateMeasure();
        var tools = HeaderTools.Children
            .Sum(c => c.DesiredSize.Width > 0 ? c.DesiredSize.Width + HeaderTools.Gap : 0);
        // The column of a collapsed link would still reserve its spacing.
        var link = HowTo.DesiredSize.Width + Header.ColumnSpacing;
        var below = title + link + tools > Header.ActualWidth - Header.Padding.Left - Header.Padding.Right;

        if (below == (Grid.GetRow(HeaderTools) == 1)) return;

        Grid.SetRow(HeaderTools, below ? 1 : 0);
        Grid.SetColumn(HeaderTools, below ? 0 : 2);
        Grid.SetColumnSpan(HeaderTools, below ? 3 : 1);
        HeaderTools.Margin = new Thickness(0, below ? 10 : 0, 0, 0);
    }

    private void DeviceBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_updating && DeviceBox.SelectedIndex >= 0)
        {
            AppServices.Devices.Choose(_shown[DeviceBox.SelectedIndex].Device);
        }
    }

    private void FindDevice_Click(object sender, RoutedEventArgs e) => AppServices.Selected?.Control.Identify();

    // The connection that is being closed, to ignore a second click.
    private DualSenseDevice? _leaving;

    private async void BluetoothOff_Click(object sender, RoutedEventArgs e)
    {
        if (AppServices.Devices.SpareBluetooth(AppServices.Devices.Selected) is not { } spare)
        {
            return;
        }

        _leaving = spare;
        BluetoothOff.IsEnabled = false;

        if (!await Task.Run(spare.DisconnectBluetooth))
        {
            _leaving = null;
        }
    }
}
