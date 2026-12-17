// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using Dualsmith.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>Columns that wrap if the width is insufficient.</summary>
public sealed partial class Columns : Grid
{
    private int _now;
    private UIElement[] _placed = [];

    /// <summary>Minimum column width.</summary>
    public double MinColumnWidth { get; set; } = 380;

    /// <summary>Relative widths like "1, 1.7", used if all columns fit. Empty = equal.</summary>
    public string Weights { get; set; } = "";

    /// <summary>Hidden children leave no gap.</summary>
    public bool SkipsHidden { get; set; }

    public Columns()
    {
        ColumnSpacing = 12;
        RowSpacing = 12;
        Loading += (_, _) =>
        {
            Arrange(Children.Count);
            if (!SkipsHidden) return;

            foreach (var child in Children)
            {
                child.RegisterPropertyChangedCallback(VisibilityProperty, (_, _) => Fit());
            }
        };
        SizeChanged += (_, e) => Fit(e.NewSize.Width);
    }

    /// <summary>Call after adding or removing children.</summary>
    public void Fit() => Fit(ActualWidth);

    private void Fit(double width)
    {
        if (width > 0)
        {
            Arrange((int)((width + 12) / (MinColumnWidth + 12)));
        }
    }

    private void Arrange(int columns)
    {
        UIElement[] shown = [.. Children.Where(c => !SkipsHidden || c.Visibility == Visibility.Visible)];
        if (shown.Length == 0) return;

        // Use as few rows as possible and balance them, so that the last one is not nearly empty.
        var rows = (int)Math.Ceiling(shown.Length / (double)Math.Clamp(columns, 1, shown.Length));
        columns = (int)Math.Ceiling(shown.Length / (double)rows);

        if (columns == _now && shown.SequenceEqual(_placed)) return;

        _now = columns;
        _placed = shown;
        var weights = Weights.Split(',');
        ColumnDefinitions.Clear();
        RowDefinitions.Clear();

        for (var i = 0; i < columns; i++)
        {
            var isWeighted = columns == shown.Length && columns == weights.Length && Weights != "";
            var weight = isWeighted ? double.Parse(weights[i], CultureInfo.InvariantCulture) : 1;
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(weight, GridUnitType.Star) });
        }

        for (var i = 0; i < shown.Length; i++)
        {
            if (i % columns == 0)
            {
                RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            SetColumn((FrameworkElement)shown[i], i % columns);
            SetRow((FrameworkElement)shown[i], i / columns);
        }
    }
}

/// <summary>A tab of <see cref="Tabs"/>.</summary>
public sealed partial class Tab : Grid
{
    /// <summary>Text key.</summary>
    public string Title { get; set; } = "";
    public string Glyph { get; set; } = "";
}

/// <summary>Tabs stay loaded, because a running calibration must not be interrupted by switching.</summary>
public sealed partial class Tabs : StackPanel
{
    private readonly SelectorBar _bar = new() { Margin = new Thickness(-12, -4, 0, 0) };

    public event Action<int>? Changed;

    /// <summary>Index of the selected tab.</summary>
    public int Chosen { get; set; }

    public Tabs()
    {
        Spacing = 12;
        Loading += (_, _) => StartColumn();
    }

    private void StartColumn()
    {
        if (_bar.Items.Count > 0) return;

        Tab[] tabs = [.. Children.OfType<Tab>()];
        foreach (var tab in tabs)
        {
            _bar.Items.Add(new SelectorBarItem
            {
                Text = Loc.T(tab.Title),
                Icon = tab.Glyph == "" ? null : new FontIcon { Glyph = tab.Glyph, Style = Ui.Style("AccentIconStyle") },
            });
        }

        _bar.SelectedItem = _bar.Items[Chosen];
        Show();
        Children.Insert(0, _bar);
        _bar.SelectionChanged += (_, _) =>
        {
            var now = _bar.Items.IndexOf(_bar.SelectedItem);
            if (now < 0) return;

            Chosen = now;
            Changed?.Invoke(now);
            Show();
        };

        void Show()
        {
            for (var i = 0; i < tabs.Length; i++)
            {
                tabs[i].Visibility = i == Chosen ? Visibility.Visible : Visibility.Collapsed;
            }
        }
    }
}
