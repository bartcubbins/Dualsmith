// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>Donation dialog.</summary>
public sealed partial class SupportDialog : ContentDialog
{
    private DonationWay _way = Donations.Ways[0];

    private SupportDialog()
    {
        InitializeComponent();
        Heart.Source = App.Window?.Sign("support", true, Heart.Width);

        foreach (var way in Donations.Ways)
        {
            var tile = new DonationTile(way, Choose);
            Grid.SetColumn(tile, Ways.Children.Count);
            Ways.Children.Add(tile);
        }

        Choose(_way);
    }

    public static async void Open(FrameworkElement at) =>
        await new SupportDialog { XamlRoot = at.XamlRoot, RequestedTheme = at.ActualTheme }.ShowAlone();

    private void Choose(DonationWay way)
    {
        _way = way;
        foreach (var tile in Ways.Children.Cast<DonationTile>())
        {
            tile.IsChosen = tile.Way == way;
        }

        Code.SpokenName = Loc.F("support.QrCode", way.Name);
        Code.Text = way.Address;
        Words.Text = Loc.F("support.PageText", way.Name);
        Act.Content = Loc.F("support.Open", way.Name);
    }

    private async void OpenPage(object sender, RoutedEventArgs e) =>
        await Windows.System.Launcher.LaunchUriAsync(new Uri(_way.Address));
}
