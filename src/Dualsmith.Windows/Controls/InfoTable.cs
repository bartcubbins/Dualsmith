// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>Table of names and values. Only changed values affect the layout.</summary>
public sealed partial class InfoTable : UserControl
{
    private readonly Grid _grid = new() { ColumnSpacing = 16, RowSpacing = 6 };
    private readonly List<Line> _lines = [];
    private bool _showsSecrets;

    private sealed record Line(string Name, TextBlock Value, bool Secret)
    {
        public string Text = "";
    }

    public InfoTable()
    {
        _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        _grid.ColumnDefinitions.Add(new ColumnDefinition());
        Content = _grid;
        IsTabStop = false;
    }

    public double NameWidth
    {
        get => _grid.ColumnDefinitions[0].Width.Value;
        set => _grid.ColumnDefinitions[0].Width = new GridLength(value);
    }

    /// <summary>Shows values that identify the controller. Hidden values are not copied either.</summary>
    public bool ShowsSecrets
    {
        get => _showsSecrets;
        set
        {
            _showsSecrets = value;
            foreach (var line in _lines)
            {
                Show(line);
            }
        }
    }

    /// <summary>Existing rows are reused.</summary>
    public InfoRow[]? Rows
    {
        get;
        set
        {
            field = value;
            foreach (var (name, text, secret) in value ?? [])
            {
                Set(name, text, secret);
            }
        }
    }

    private void Show(Line line)
    {
        var text = line.Secret && !_showsSecrets ? "••••••••" : line.Text;
        if (line.Value.Text != text)
        {
            line.Value.Text = text;
        }
    }

    /// <param name="secret">Identifies this controller, like a serial number.</param>
    public void Set(string name, string value, bool secret = false)
    {
        name = Loc.T(name);
        value = Loc.T(value);

        var known = _lines.Find(l => l.Name == name);
        if (known != null)
        {
            known.Text = value;
            Show(known);
            return;
        }

        _grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var label = Ui.Note(name);
        var text = new TextBlock
        {
            Style = Ui.Style("ValueStyle"),
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true
        };
        Grid.SetRow(label, _lines.Count);
        Grid.SetRow(text, _lines.Count);
        Grid.SetColumn(text, 1);
        _grid.Children.Add(label);
        _grid.Children.Add(text);

        var line = new Line(name, text, secret) { Text = value };
        _lines.Add(line);
        Show(line);
    }

    public override string ToString() => string.Join('\n', _lines.Select(l => $"{l.Name,-28}{l.Value.Text}"));
}
