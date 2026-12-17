// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.History;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>Shows whether the gyroscope drifts.</summary>
public sealed partial class GyroVerdict : UserControl
{
    public GyroVerdict() => InitializeComponent();

    public GyroCalibrationViewModel? Vm
    {
        get;
        set
        {
            field = value;
            Bindings.Update();
        }
    }

    private static string Sign(CheckResult result) => result == CheckResult.Waiting ? "\uE946" : Ui.ResultSign(result);
}
