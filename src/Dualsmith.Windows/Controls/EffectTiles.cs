// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using Dualsmith.Core;
using Dualsmith.Core.Effects;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Dualsmith.Controls;

/// <summary>Selectable effects with a preview. Only the selected and the hovered one are animated.</summary>
public sealed partial class EffectTiles : UserControl
{
    private const double MinTileWidth = 88, Gap = 8, LineHeight = 15, PictureHeight = 24;

    private sealed record Shown(EffectPicture Picture, WriteableBitmap Bitmap, ToggleButton Button);

    private readonly List<Shown> _tiles = [];
    private readonly Grid _grid = new() { ColumnSpacing = Gap, RowSpacing = Gap };
    private Func<object> _look = () => 0;
    private object? _drawn;
    private long _last = Stopwatch.GetTimestamp();
    private int _columns;

    /// <param name="vm">Notifies about a changed selection.</param>
    public void Show(EffectSet effects, INotifyPropertyChanged vm)
    {
        _look = effects.Look;
        foreach (var tile in effects.Tiles)
        {
            Add(tile, vm);
        }

        Fit(MinTileWidth * 5);
        _grid.SizeChanged += (_, e) => Fit(e.NewSize.Width);
        Content = _grid;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        IsTabStop = false;
        Update();
    }

    private void Add(EffectTile tile, INotifyPropertyChanged vm)
    {
        var bitmap = new WriteableBitmap(EffectPicture.Width, EffectPicture.Height);
        var name = new TextBlock
        {
            Text = Loc.T(tile.Text),
            FontSize = 12,
            LineHeight = LineHeight,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            MaxLines = 2,
            Margin = new Thickness(-3, 0, -3, 0),
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.WrapWholeWords,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetRow(name, 1);

        // Reserve two lines for each caption, so that all tiles have the same height.
        var content = new Grid { RowSpacing = 5 };
        content.RowDefinitions.Add(new RowDefinition());
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2 * LineHeight) });
        content.Children.Add(Frame(tile.Picture, bitmap));
        content.Children.Add(name);

        var button = new ToggleButton
        {
            Content = content,
            Padding = new Thickness(6, 6, 6, 7),
            Style = Ui.Style("TileStyle"),
            VerticalAlignment = VerticalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch
        };
        AutomationProperties.SetName(button, Loc.T(tile.Text));
        ToolTipService.SetToolTip(button, Loc.T(tile.Text));

        void Mark() => button.IsChecked = tile.IsChosen();

        button.Click += (_, _) =>
        {
            tile.Choose();
            // Restores the check mark after clicking the selected tile.
            Mark();
        };
        Ui.Bind(vm, "", Mark);
        _grid.Children.Add(button);
        _tiles.Add(new Shown(tile.Picture, bitmap, button));
    }

    private static Border Frame(EffectPicture picture, WriteableBitmap bitmap)
    {
        var corners = new CornerRadius(4);
        if (picture is not PlayerLightsPicture)
        {
            return new Border
            {
                MinHeight = PictureHeight,
                CornerRadius = corners,
                Background = new ImageBrush { ImageSource = bitmap, Stretch = Stretch.Fill }
            };
        }

        // Player LEDs keep their aspect ratio in tiles of any height.
        var (r, g, b) = EffectPicture.Dark;
        return new Border
        {
            CornerRadius = corners,
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, r, g, b)),
            Child = new Border
            {
                Height = PictureHeight,
                CornerRadius = corners,
                Background = new ImageBrush { ImageSource = bitmap, Stretch = Stretch.UniformToFill }
            }
        };
    }

    // Uses as few rows as possible with a similar number of tiles, so that the last row never has just one.
    private void Fit(double width)
    {
        var max = Math.Max(1, (int)((width + Gap) / (MinTileWidth + Gap)));
        var rows = Math.Max(1, (int)Math.Ceiling(_tiles.Count / (double)max));
        Arrange((int)Math.Ceiling(_tiles.Count / (double)rows));
    }

    private void Arrange(int columns)
    {
        if (columns == _columns) return;

        _columns = columns;
        _grid.ColumnDefinitions.Clear();
        _grid.RowDefinitions.Clear();

        for (var i = 0; i < columns; i++)
        {
            _grid.ColumnDefinitions.Add(new ColumnDefinition());
        }

        for (var i = 0; i < _tiles.Count; i++)
        {
            if (i % columns == 0)
            {
                _grid.RowDefinitions.Add(new RowDefinition());
            }

            Grid.SetRow(_tiles[i].Button, i / columns);
            Grid.SetColumn(_tiles[i].Button, i % columns);
        }
    }

    /// <param name="plays">False if the effect is turned off, which stops the animation.</param>
    public void Update(bool plays = true)
    {
        var passed = Math.Min(Stopwatch.GetElapsedTime(_last).TotalSeconds, 0.1);
        _last = Stopwatch.GetTimestamp();
        var look = _look();
        var changed = !look.Equals(_drawn);
        _drawn = look;

        foreach (var (picture, bitmap, button) in _tiles)
        {
            var moves = !AppServices.Settings.Settings.SimpleMode
                && picture.Moves
                && (button.IsPointerOver || (plays && button.IsChecked == true));
            if (!moves && !changed) continue;

            picture.Draw(moves ? passed : 0);
            picture.Pixels.CopyTo(bitmap.PixelBuffer);
            bitmap.Invalidate();
        }
    }
}
