// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>Axis values with the colours of their lines.</summary>
public sealed partial class AxisLegend : UserControl
{
    public AxisLegend() => InitializeComponent();

    public AxisTexts Values
    {
        get;
        set
        {
            field = value;
            AtX.Text = value.X;
            AtY.Text = value.Y;
            AtZ.Text = value.Z;
        }
    }
}
