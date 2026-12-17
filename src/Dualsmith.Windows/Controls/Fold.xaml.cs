// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;

namespace Dualsmith.Controls;

/// <summary>Collapsible section with an icon and a title.</summary>
[ContentProperty(Name = nameof(Children))]
public sealed partial class Fold : UserControl
{
    private string _title = "";
    private HashSet<string>? _opened;

    public Fold() => InitializeComponent();

    public UIElementCollection Children => Inner.Children;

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
            AutomationProperties.SetName(Section, Heading.Text);
        }
    }

    /// <summary>Titles of expanded sections, preserved when the page is recreated.</summary>
    public HashSet<string>? Opened
    {
        get => _opened;
        set
        {
            _opened = value;
            Section.IsExpanded = value?.Contains(_title) == true;
        }
    }

    private void Opens(Expander sender, ExpanderExpandingEventArgs args) => _opened?.Add(_title);

    private void Closed(Expander sender, ExpanderCollapsedEventArgs args) => _opened?.Remove(_title);
}
