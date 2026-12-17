// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>Settings of a trigger with its response curve.</summary>
public sealed partial class TriggerCard : UserControl
{
    private TriggerViewModel Vm { get; }

    public TriggerCard(TriggerViewModel vm)
    {
        Vm = vm;
        InitializeComponent();
        All.Title = vm.Name;
        Graph.Show(vm.Response);
        Ui.Bind(vm, "", Graph.Redraw);
    }

    public void Update() => Graph.Update(Vm.Pressed);
}
