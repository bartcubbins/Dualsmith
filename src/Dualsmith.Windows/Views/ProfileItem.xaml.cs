// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>A profile in the list of the Game profiles page.</summary>
public sealed partial class ProfileItem : ListViewItem
{
    internal GameRow Game { get; }

    internal ProfileItem(GameRow game)
    {
        Game = game;
        InitializeComponent();
    }
}
