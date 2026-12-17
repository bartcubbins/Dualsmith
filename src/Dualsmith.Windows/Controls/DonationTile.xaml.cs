// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;

namespace Dualsmith.Controls;

/// <summary>A selectable donation method.</summary>
public sealed partial class DonationTile : UserControl
{
    private readonly Action<DonationWay> _choose;

    public DonationWay Way { get; }

    public bool IsChosen
    {
        set => Tile.IsChecked = value;
    }

    public DonationTile(DonationWay way, Action<DonationWay> choose)
    {
        Way = way;
        _choose = choose;
        InitializeComponent();
        Plate.Fill = Ui.ToBrush(way.Color);
        Sign.Data = (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), way.Sign);
        Words.Text = way.Name;
        AutomationProperties.SetName(Tile, way.Name);
    }

    private void Choose(object sender, RoutedEventArgs e) => _choose(Way);
}
