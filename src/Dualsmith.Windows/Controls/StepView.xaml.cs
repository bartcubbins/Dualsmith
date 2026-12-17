// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <param name="Name">Text key.</param>
public sealed record StepName(int Number, string Name);

/// <summary>Layout of the calibration dialogs: steps, instruction and picture.</summary>
public sealed partial class StepView : UserControl
{
    public const double Gap = 14;

    public StepView() => InitializeComponent();
}
