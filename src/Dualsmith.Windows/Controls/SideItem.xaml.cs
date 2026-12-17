// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>Item of <see cref="SideList"/> with an icon, a name and a status text.</summary>
public sealed partial class SideItem : ListViewItem
{
    private string _title = "";

    public SideItem() => InitializeComponent();

    public string Glyph
    {
        get => Sign.Glyph;
        set => Sign.Glyph = value;
    }

    /// <summary>Text key.</summary>
    public string Title
    {
        get => _title;
        set
        {
            _title = value;
            Heading.Text = Loc.T(value);
        }
    }

    /// <summary>Short status text.</summary>
    public string State
    {
        get => Words.Text;
        set
        {
            Words.Text = Loc.State(value);
            AutomationProperties.SetName(this, $"{Heading.Text}, {Words.Text}");
        }
    }

    /// <summary>Check result, shown as an icon at the end.</summary>
    public CheckRow? Result
    {
        get;
        set
        {
            if (value == null || value.Value == field?.Value) return;

            field = value;
            Words.Text = value.Value;
            Words.Style = Mark.Style = Ui.ResultStyle(value.Result);
            Mark.Text = Ui.ResultSign(value.Result);
            Mark.Visibility = Visibility.Visible;
            AutomationProperties.SetName(this, $"{Heading.Text}: {value.Value}");
        }
    }
}
