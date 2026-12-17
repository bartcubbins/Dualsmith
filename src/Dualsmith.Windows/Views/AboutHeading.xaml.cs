// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>Icon, name and version of the app.</summary>
public sealed partial class AboutHeading : UserControl
{
    private string Version { get; } = Loc.F("settings.AboutVersion", Updates.Current.ToString(3));

    public AboutHeading() => InitializeComponent();
}
