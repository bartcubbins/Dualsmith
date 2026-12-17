// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>Large number with a caption.</summary>
public sealed partial class StatTile : UserControl
{
    public StatTile() => InitializeComponent();

    /// <summary>Text key.</summary>
    public string Caption
    {
        get => Title.Text;
        set => Title.Text = Loc.T(value);
    }

    public string Value
    {
        get => Number.Text;
        set
        {
            var text = Loc.T(value);
            if (Number.Text != text)
            {
                Number.Text = text;
            }
        }
    }
}
