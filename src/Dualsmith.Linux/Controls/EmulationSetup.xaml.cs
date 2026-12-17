// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Dualsmith.Platform;
using Dualsmith.ViewModels;

namespace Dualsmith.Controls;

/// <summary>
/// Requirements for emulation on Linux: write access to the kernel interfaces that create virtual controllers.
/// </summary>
public sealed partial class EmulationSetup : UserControl
{
    private DeviceContext? _ctx;

    public EmulationSetup() => InitializeComponent();

    public EmulationViewModel? Vm { get; private set; }

    /// <summary>Only used on Windows, where drivers are managed here.</summary>
    public bool IsOpen => false;

    /// <summary>Emulation has become available, so the page has to refresh.</summary>
    public event Action? Changed;

    /// <summary>Why this emulation is unavailable, or empty.</summary>
    public static string GetBlockReason(EmulationTarget target) => "";

    public static bool CanChoose(EmulationTarget target) => true;

    internal void Show(DeviceContext ctx, EmulationViewModel vm, bool isOpen)
    {
        (_ctx, Vm) = (ctx, vm);
        Bindings.Update();
        Ui.Bind(vm, nameof(vm.Problem), () => Access.Visibility = VisibleIf.Not(
            vm.Problem is not ("emulation.NoAccessToVirtualUsb" or "emulation.NoAccessToUhid")));
    }

    // The distribution packages give all local users access to the controllers. The virtual USB ports need the name of
    // the user, so permission is only requested when they are used.
    private async void Allow(object sender, RoutedEventArgs e)
    {
        if (_ctx is not { } ctx) return;

        Access.IsEnabled = false;
        var problem = await SystemAccess.Allow();
        Access.IsEnabled = true;
        AccessProblem.Text = Loc.T(problem);
        AccessProblem.Visibility = VisibleIf.Not(problem == "");

        if (problem == "")
        {
            await ctx.Control.SwitchEmulation(ctx.Profile.Emulation.Target);
            Changed?.Invoke();
        }
    }
}
