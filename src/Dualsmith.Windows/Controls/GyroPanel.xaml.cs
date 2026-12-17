// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>Compact gyroscope calibration, shown next to its settings.</summary>
public sealed partial class GyroPanel : UserControl
{
    public GyroPanel() => InitializeComponent();

    /// <summary>The user started the calibration.</summary>
    public event Action? Started;

    public GyroCalibrationViewModel? Vm
    {
        get;
        set
        {
            field = value;
            Bindings.Update();
        }
    }

    private void Calibrate(object sender, RoutedEventArgs e) => Started?.Invoke();
}
