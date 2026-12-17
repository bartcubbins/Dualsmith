// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core.DualSense;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>Shared settings for both sticks, with a preview of the result.</summary>
public sealed partial class BothSticks : UserControl
{
    private readonly SoftwareCalibrationViewModel _vm;

    // The settings of the right stick follow the left one.
    private StickViewModel Stick => _vm.Left;

    public BothSticks(SoftwareCalibrationViewModel vm)
    {
        _vm = vm;
        InitializeComponent();
        LeftPlace.Show(vm, vm.Left);
        RightPlace.Show(vm, vm.Right);
        Graph.Show(vm.Left.Response);
        Ui.Bind(vm, "", Graph.Redraw);
    }

    public void Update(InputState s)
    {
        LeftPlace.Update(s.LeftX, s.LeftY);
        RightPlace.Update(s.RightX, s.RightY);
        Graph.Update(Math.Max(_vm.Left.Tilt(s.LeftX, s.LeftY), _vm.Right.Tilt(s.RightX, s.RightY)));
    }
}
