// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>Connection statistics: report rate, gaps and losses.</summary>
public sealed partial class ConnectionPanel : UserControl
{
    private TesterViewModel? Vm { get; set; }

    public ConnectionPanel() => InitializeComponent();

    /// <summary>Call once.</summary>
    public void Show(DeviceContext ctx, TesterViewModel vm)
    {
        Vm = vm;
        Bindings.Update();
        AboutBluetooth.Visibility = ctx.Device.IsBluetooth ? Visibility.Visible : Visibility.Collapsed;
    }
}
