// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>Four bars for the Bluetooth connection quality. Hidden if connected by cable.</summary>
public sealed partial class LinkBars : UserControl
{
    public LinkBars() => InitializeComponent();

    public LinkQuality Quality
    {
        get;
        set
        {
            if (field == value) return;

            field = value;
            Visibility = value == LinkQuality.None ? Visibility.Collapsed : Visibility.Visible;
            Bars.Glyph = Battery.Bars(value);

            var text = Battery.Text(value);
            ToolTipService.SetToolTip(this, text);
            AutomationProperties.SetName(this, text);
        }
    }
}
