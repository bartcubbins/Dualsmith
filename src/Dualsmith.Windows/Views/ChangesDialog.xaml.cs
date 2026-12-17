// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>Release notes, newest version first.</summary>
public sealed partial class ChangesDialog : ContentDialog
{
    public ChangesDialog(IReadOnlyList<AppRelease> releases)
    {
        InitializeComponent();
        Repeater.SetItems(Releases, releases);
    }
}
