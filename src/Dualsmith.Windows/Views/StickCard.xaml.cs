// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>Settings of a single stick.</summary>
public sealed partial class StickCard : UserControl
{
    private StickViewModel Stick { get; }

    /// <param name="name">Text key.</param>
    public StickCard(SoftwareCalibrationViewModel vm, StickViewModel stick, string name)
    {
        Stick = stick;
        InitializeComponent();
        All.Title = name;
        Place.Show(vm, stick);
        Graph.Show(stick.Response);
        Ui.Bind(vm, "", Graph.Redraw);
    }

    public void Update(byte x, byte y)
    {
        Place.Update(x, y);
        Graph.Update(Stick.Tilt(x, y));
    }
}
