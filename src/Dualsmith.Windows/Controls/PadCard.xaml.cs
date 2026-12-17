// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>A connected controller with its battery level. Clicking selects it.</summary>
public sealed partial class PadCard : UserControl
{
    private readonly DualSenseDevice _device;

    public PadCard(DualSenseDevice device, string name)
    {
        _device = device;
        InitializeComponent();
        var ctx = AppServices.GetContext(device)!;
        Picture.Follow(() => AppServices.GetSkin(ctx), 58);
        Heading.Text = name.Replace(" (Bluetooth)", "").Replace(" (USB)", "");
        Connection.Glyph = device.IsBluetooth ? "\uE702" : "\uE88E";
        AutomationProperties.SetName(Card, name);
        Show();
    }

    public void Show()
    {
        Card.IsChecked = AppServices.Devices.Selected == _device;
        var s = _device.State;
        Charge.Visibility = s.IsFullReport ? Visibility.Visible : Visibility.Collapsed;
        Charge.Look = Battery.GetLook(s);
        Link.Quality = _device.Link;
        Percent.Text = s.IsFullReport ? Battery.Text(s) : "";
    }

    private void Choose(object sender, RoutedEventArgs e)
    {
        Card.IsChecked = true;
        AppServices.Devices.Choose(_device);
    }
}
