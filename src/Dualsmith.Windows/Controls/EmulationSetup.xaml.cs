// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Dualsmith.Platform;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>
/// Requirements for emulation on Windows: the drivers for creating virtual controllers and for hiding the physical one.
/// </summary>
public sealed partial class EmulationSetup : UserControl
{
    private DeviceContext? _ctx;

    private DriversViewModel Drivers { get; } = DriversViewModel.Read();

    public EmulationSetup()
    {
        InitializeComponent();
        var state = (DataTemplate)Resources["DriverState"];
        foreach (var driver in Drivers.All.Where(d => !d.WaitsForRestart))
        {
            DriverLine.Children.Add(Repeater.CreateElement(state, driver));
        }
    }

    public EmulationViewModel? Vm { get; private set; }

    /// <summary>The driver section is expanded. Preserved when the page is recreated.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>A driver was installed or removed, so the page has to refresh.</summary>
    public event Action? Changed;

    /// <summary>Why this emulation is unavailable, or empty.</summary>
    public static string GetBlockReason(EmulationTarget target) => DriversViewModel.GetBlockReason(target);

    public static bool CanChoose(EmulationTarget target) => GetBlockReason(target) == "";

    internal void Show(DeviceContext ctx, EmulationViewModel vm, bool isOpen)
    {
        _ctx = ctx;
        Vm = vm;
        Bindings.Update();
        Open(isOpen || Drivers.All.Any(d => d.Installer.IsBusy));
        Ui.Bind(vm, nameof(vm.Problem), () =>
        {
            if (vm.Problem == "emulation.TheUsbDriverIsNotInstalled")
            {
                Open(true);
            }
        });
    }

    private void Open(bool open)
    {
        Manage.IsChecked = IsOpen = open &= Drivers.CanManage;
        if (open && _ctx is { IsShow: false })
        {
            _ = Task.Run(WindowsDrivers.Versions.CheckIfDue);
        }

        DriverCards.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SwitchDrivers(object sender, RoutedEventArgs e) => Open(Manage.IsChecked == true);

    private void ShowDrivers(object sender, RoutedEventArgs e) => Open(true);

    private void OnDriverInstalled(DriverRow driver)
    {
        if (!driver.IsInstalled)
        {
            IsOpen = false;
            // Clears the message about the missing driver.
            if (driver.Installer != WindowsDrivers.Hiding)
            {
                _ctx?.Control.StopEmulation();
            }
        }

        Changed?.Invoke();
    }
}
