// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace Dualsmith.Controls;

/// <summary>Predefined colours, followed by a custom one.</summary>
public sealed partial class ColorSwatches : UserControl
{
    private const double Size = 30;
    // Space between the ring and the circle.
    private const double Edge = 4;

    private static readonly (Rgb Color, string Name)[] Ready =
    [
        (new(0, 80, 255), "lighting.Blue"), (new(0, 180, 255), "lighting.LightBlue"),
        (new(0, 200, 90), "lighting.Green"),
        (new(255, 200, 0), "lighting.Yellow"), (new(255, 90, 0), "lighting.Orange"),
        (new(255, 0, 0), "lighting.Red"), (new(255, 0, 120), "lighting.Pink"), (new(130, 0, 255), "lighting.Purple"),
        (new(255, 255, 255), "lighting.White"),
    ];

    /// <summary>Text key.</summary>
    public string Header { get; set; } = "";

    public Setting<Rgb>? Setting
    {
        get;
        set
        {
            field = value;
            if (value != null)
            {
                Show(value);
            }
        }
    }

    private void Show(Setting<Rgb> setting)
    {
        // Room for the selection ring.
        var row = new WrapRow { Gap = 5, Margin = new Thickness(-4, 0, 0, 0) };
        foreach (var (color, name) in Ready)
        {
            Add(
                name,
                new SolidColorBrush(ToColor(color)),
                () => setting.Value == color).Click += (_, _) => setting.Value = color;
        }

        var picker = new ColorPicker
            { Color = ToColor(setting.Value), IsAlphaEnabled = false, IsMoreButtonVisible = true };
        picker.ColorChanged += (_, e) => setting.Value = new Rgb(e.NewColor.R, e.NewColor.G, e.NewColor.B);
        Ui.Bind(setting, nameof(setting.Value), () =>
        {
            var now = ToColor(setting.Value);
            if (picker.Color != now)
            {
                picker.Color = now;
            }
        });
        Add(
            "lighting.CustomColor",
            Palette(),
            () => Ready.All(r => r.Color != setting.Value)).Flyout = new Flyout { Content = picker };

        var all = Ui.Stack(Ui.Text(Header), row);
        all.Spacing = 4;
        Content = all;
        IsTabStop = false;
        AutomationProperties.SetName(this, Loc.T(Header));

        Button Add(string name, Brush fill, Func<bool> chosen)
        {
            // With layout rounding the circle would not be centred in its ring.
            var ring = new Ellipse { Style = Ui.Style("RingStyle"), UseLayoutRounding = false };
            var circle = new Ellipse { Margin = new Thickness(Edge), Fill = fill, UseLayoutRounding = false };
            var outline = new Ellipse
            {
                Margin = new Thickness(Edge),
                Style = Ui.Style("PlotGrid"),
                Opacity = 0.35,
                UseLayoutRounding = false
            };
            Ui.Bind(setting, nameof(setting.Value), () => ring.Opacity = chosen() ? 1 : 0);
            var button = new Button
            {
                Width = Size,
                Height = Size,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(Size / 2),
                BorderThickness = new Thickness(0),
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch,
                Content = new Grid { UseLayoutRounding = false, Children = { ring, circle, outline } },
            };

            AutomationProperties.SetName(button, Loc.T(name));
            ToolTipService.SetToolTip(button, Loc.T(name));
            row.Children.Add(button);

            return button;
        }
    }

    private static Windows.UI.Color ToColor(Rgb c) => Windows.UI.Color.FromArgb(255, c.R, c.G, c.B);

    private static LinearGradientBrush Palette()
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        Rgb[] colors =
        [
            new(255, 40, 40), new(255, 200, 0), new(0, 210, 90), new(0, 160, 255), new(150, 60, 255),
            new(255, 40, 160)
        ];
        for (var i = 0; i < colors.Length; i++)
        {
            brush.GradientStops.Add(
                new GradientStop { Color = ToColor(colors[i]), Offset = i / (colors.Length - 1.0) });
        }

        return brush;
    }
}
