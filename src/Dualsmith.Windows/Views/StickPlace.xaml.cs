// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core.Calibration;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>Calibrated position of a stick and its accuracy.</summary>
public sealed partial class StickPlace : UserControl
{
    private StickViewModel? _stick;

    public StickPlace()
    {
        InitializeComponent();
        Title = "";
    }

    /// <summary>Text key, empty if the name is shown elsewhere.</summary>
    public string Title
    {
        get => Heading.Text;
        set => BoundText.SetText(Heading, value);
    }

    /// <summary>Call once.</summary>
    public void Show(SoftwareCalibrationViewModel vm, StickViewModel stick)
    {
        _stick = stick;
        Ui.Bind(vm, nameof(vm.IsCalibrated), () =>
            BoundText.SetText(Quality, vm.IsCalibrated ? CalibrationPage.Quality(stick) : ""));
    }

    public void Update(byte x, byte y)
    {
        if (_stick is { Model: var s })
        {
            Plot.Update(StickProcessor.Process(x, y, s), StickProcessor.Normalize(x, y), s.InnerDeadzone);
        }
    }
}
