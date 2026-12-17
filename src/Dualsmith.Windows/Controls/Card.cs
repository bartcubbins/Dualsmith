// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;

namespace Dualsmith.Controls;

/// <summary>Group of related settings with an optional title.</summary>
[ContentProperty(Name = nameof(Children))]
public sealed partial class Card : UserControl
{
    private readonly StackPanel _all = new() { Spacing = 12 };
    private readonly Border _frame = new() { Style = Ui.Style("CardStyle") };
    private Panel? _head;

    public Card()
    {
        _frame.Child = _all;
        Content = _frame;
        IsTabStop = false;
        Loading += (_, _) =>
        {
            if (_head == null && Title != "")
            {
                _all.Children.Insert(0, _head = CreateHeader());
            }
        };
    }

    public UIElementCollection Children => _all.Children;

    public string Glyph { get; set; } = "";

    /// <summary>Text key. Must be set before the card is loaded, like all properties here.</summary>
    public string Title { get; set; } = "";

    /// <summary>Text keys, separated by commas. Shown in a tooltip button.</summary>
    public string Hint { get; set; } = "";

    /// <summary>Shows the "Experimental" badge.</summary>
    public bool IsExperimental { get; set; }

    /// <summary>Placed after the title.</summary>
    public FrameworkElement? Beside { get; set; }

    /// <summary>Placed below the content and fills the remaining height.</summary>
    public FrameworkElement? Rest
    {
        get;
        set
        {
            field = value;
            _frame.Child = null;
            var both = new Grid { RowSpacing = 12 };
            both.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            both.RowDefinitions.Add(new RowDefinition());
            both.Children.Add(_all);
            both.Children.Add(value);
            Grid.SetRow(value, 1);
            _frame.Child = both;
        }
    }

    /// <summary>Optional switch in the header that enables the whole card.</summary>
    public Setting<bool>? Switch { get; set; }

    public double Gap
    {
        get => _all.Spacing;
        set => _all.Spacing = value;
    }

    private Panel CreateHeader()
    {
        var title = Ui.Heading(Title);
        List<FrameworkElement> parts = [title];

        if (Glyph != "")
        {
            parts.Insert(0, new FontIcon { Glyph = Glyph, FontSize = 16, Style = Ui.Style("AccentIconStyle") });
        }

        if (IsExperimental)
        {
            parts.Add(new Badge());
        }

        if (Hint != "")
        {
            parts.Add(new Hint { Keys = Hint });
        }

        if (Beside != null)
        {
            parts.Add(Beside);
        }

        if (Switch is not { } isOn)
        {
            var row = new StackPanel
            {
                Spacing = 8,
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 2)
            };
            foreach (var part in parts)
            {
                row.Children.Add(part);
            }

            return row;
        }

        // Wrap long titles before the switch.
        var line = new Grid { ColumnSpacing = 8 };
        var wraps = parts[^1] == title;
        if (wraps)
        {
            title.TextWrapping = TextWrapping.Wrap;
        }

        foreach (var part in parts)
        {
            Add(part, wraps && part == title);
        }

        if (!wraps)
        {
            line.ColumnDefinitions.Add(new ColumnDefinition());
        }

        var toggle = Toggle.CreateControl();
        toggle.Margin = new Thickness(0, -10, -12, -10);
        toggle.HorizontalAlignment = HorizontalAlignment.Right;
        AutomationProperties.SetName(toggle, title.Text);
        Toggle.Bind(toggle, isOn);
        Add(toggle, false);
        return line;

        void Add(FrameworkElement part, bool isWide)
        {
            Grid.SetColumn(part, line.ColumnDefinitions.Count);
            line.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = isWide ? new GridLength(1, GridUnitType.Star) : GridLength.Auto
            });
            line.Children.Add(part);
        }
    }
}

/// <summary>Marks features that are new or rely on undocumented behaviour.</summary>
public sealed partial class Badge : UserControl
{
    public Badge()
    {
        Content = new Border
        {
            Child = new TextBlock { Text = Loc.T("common.Experimental"), Style = Ui.Style("ExperimentalTextStyle") },
            Style = Ui.Style("ExperimentalStyle"),
        };
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        IsTabStop = false;
        ToolTipService.SetToolTip(this, Loc.T("common.ExperimentalHint"));
    }
}

/// <summary>Button that shows an explanation.</summary>
public sealed partial class Hint : UserControl
{
    private string _keys = "";

    public Hint()
    {
        VerticalAlignment = VerticalAlignment.Center;
        IsTabStop = false;
    }

    /// <summary>Text keys, separated by commas.</summary>
    public string Keys
    {
        get => _keys;
        set
        {
            _keys = value;
            var text = string.Join("\n\n", value.Split(',', StringSplitOptions.TrimEntries).Select(Loc.T));

            TextBlock Words() => new() { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 340 };

            var button = new Button
            {
                Content = Ui.Icon("\uE946", 14),
                Padding = new Thickness(5),
                Margin = new Thickness(0, -4, 0, -4),
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
                Flyout = new Flyout { Content = Words() },
            };
            AutomationProperties.SetName(button, Loc.T("common.Explanation"));
            AutomationProperties.SetHelpText(button, text);
            ToolTipService.SetToolTip(button, new ToolTip { Content = Words() });
            Content = button;
        }
    }
}
