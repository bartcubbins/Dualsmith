// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections;
using System.Runtime.CompilerServices;
using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace Dualsmith.Controls;

// Editors for the settings pages. Each one is bound to a Setting of a view model. Headers are text keys.

/// <summary>Label on the left, control on the right.</summary>
[ContentProperty(Name = nameof(Control))]
public partial class Row : UserControl
{
    private readonly Grid _all = new() { ColumnSpacing = 12, MinHeight = 34 };
    private readonly TextBlock _name = Ui.Text();
    // Name and the elements next to it.
    private StackPanel? _line;
    private FrameworkElement? _control;
    private string _header = "";

    public Row()
    {
        _all.ColumnDefinitions.Add(new ColumnDefinition());
        _all.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _all.Children.Add(_name);
        Content = _all;
        IsTabStop = false;
        IsEnabledChanged += (_, _) => _all.Opacity = IsEnabled ? 1 : 0.5;
    }

    public string Header
    {
        get => _header;
        set
        {
            _header = value;
            _name.Text = Loc.T(value);

            if (_control != null)
            {
                AutomationProperties.SetName(_control, _name.Text);
            }
        }
    }

    /// <summary>Icon in front of the name.</summary>
    public string Glyph
    {
        set => AddBesideName(new FontIcon { Glyph = value, FontSize = 16, Style = Ui.Style("AccentIconStyle") }, true);
    }

    /// <summary>Text keys, separated by commas. Shown in a tooltip button.</summary>
    public string Hint
    {
        set => AddBesideName(new Hint { Keys = value }, false);
    }

    public bool IsExperimental
    {
        set
        {
            if (value)
            {
                AddBesideName(new Badge(), false);
            }
        }
    }

    private void AddBesideName(FrameworkElement part, bool isBefore)
    {
        if (_line == null)
        {
            _all.Children.Remove(_name);
            _line = new StackPanel { Spacing = 8, Orientation = Orientation.Horizontal, Children = { _name } };
            _all.Children.Insert(0, _line);
        }

        _line.Children.Insert(isBefore ? 0 : _line.Children.Count, part);
    }

    public FrameworkElement? Control
    {
        get => _control;
        set
        {
            if (_control != null)
            {
                _all.Children.Remove(_control);
            }

            _control = value;
            if (value == null) return;

            value.HorizontalAlignment = HorizontalAlignment.Right;
            value.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(value, 1);
            AutomationProperties.SetName(value, _name.Text);
            _all.Children.Add(value);
        }
    }
}

public sealed partial class Toggle : Row
{
    private readonly ToggleSwitch _switch = CreateControl();
    private Setting<bool>? _setting;

    public Toggle() => Control = _switch;

    public Setting<bool>? Setting
    {
        get => _setting;
        set
        {
            _setting = value;
            if (value != null)
            {
                Bind(_switch, value);
            }
        }
    }

    /// <summary>Creates a switch without its label area.</summary>
    internal static ToggleSwitch CreateControl() =>
        new() { OnContent = null, OffContent = null, MinWidth = 0, Margin = new Thickness(0, -4, -12, -4) };

    internal static void Bind(ToggleSwitch to, Setting<bool> setting)
    {
        Ui.Bind(setting, nameof(setting.Value), () => to.IsOn = setting.Value);
        to.Toggled += (_, _) => setting.Value = to.IsOn;
    }
}

/// <summary>List of values with their texts, as an array of (value, text key) and a setting of the same type.</summary>
internal static class Pick
{
    public static ComboBox CreateControl(string header)
    {
        var box = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        if (header != "")
        {
            AutomationProperties.SetName(box, Loc.T(header));
        }

        return box;
    }

    public static void Bind(ComboBox box, object? items, ISetting? setting)
    {
        if (items is not IList list || setting == null) return;

        var all = list.Cast<ITuple>().Select(i => (Value: i[0], Text: Loc.T((string)i[1]!))).ToArray();

        int Index() => Array.FindIndex(all, i => Equals(i.Value, setting.Any));

        box.ItemsSource = all.Select(i => i.Text).ToList();
        Ui.Bind(setting, nameof(Setting<bool>.Value), () => box.SelectedIndex = Index());
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex >= 0)
            {
                setting.Any = all[box.SelectedIndex].Value;
            }
        };
    }
}

/// <summary>Row with a dropdown.</summary>
public sealed partial class Combo : Row
{
    private readonly ComboBox _box = Pick.CreateControl("");
    private object? _items;
    private ISetting? _setting;

    public Combo()
    {
        _box.Width = 220;
        Control = _box;
    }

    /// <summary>Pairs of a value and its text.</summary>
    public object? Items
    {
        get => _items;
        set => Pick.Bind(_box, _items = value, _setting);
    }

    public ISetting? Setting
    {
        get => _setting;
        set => Pick.Bind(_box, _items, _setting = value);
    }
}

/// <summary>Dropdown with an optional label above it, for narrow columns.</summary>
public sealed partial class Choice : UserControl
{
    private readonly ComboBox _box = Pick.CreateControl("");
    private readonly TextBlock _name = Ui.Text();
    private object? _items;
    private ISetting? _setting;
    private string _header = "";

    public Choice()
    {
        _name.Visibility = Visibility.Collapsed;
        Content = new StackPanel { Spacing = 4, Children = { _name, _box } };
        IsTabStop = false;
    }

    public string Header
    {
        get => _header;
        set
        {
            _header = value;
            _name.Text = Loc.T(value);
            _name.Visibility = VisibleIf.Filled(value);
            AutomationProperties.SetName(_box, _name.Text);
        }
    }

    /// <summary>Pairs of a value and its text.</summary>
    public object? Items
    {
        get => _items;
        set => Pick.Bind(_box, _items = value, _setting);
    }

    public ISetting? Setting
    {
        get => _setting;
        set => Pick.Bind(_box, _items, _setting = value);
    }

    /// <summary>Screen reader text if the label is elsewhere.</summary>
    public string SpokenName
    {
        get => AutomationProperties.GetName(_box);
        set => AutomationProperties.SetName(_box, value);
    }
}

/// <summary>Slider with its label and value above it.</summary>
public sealed partial class SliderRow : UserControl
{
    private readonly TextBlock _name = Ui.Text();

    private readonly TextBlock _value = new()
    {
        Style = Ui.Style("NumberStyle"),
        HorizontalAlignment = HorizontalAlignment.Right
    };

    private readonly Slider _slider = new()
    {
        IsThumbToolTipEnabled = false,
        HorizontalAlignment = HorizontalAlignment.Stretch,
        Margin = new Thickness(0, -6, 0, -6),
    };

    private Setting<double>? _setting;
    private string _header = "";
    private string? _words;
    private bool _isBound;

    public SliderRow()
    {
        Content = new StackPanel { Children = { new Grid { Children = { _name, _value } }, _slider } };
        IsTabStop = false;
        // Set the range first, otherwise the slider would coerce the value.
        Loading += (_, _) =>
        {
            if (!_isBound && _setting != null)
            {
                Bind(_setting);
            }
        };
    }

    public string Header
    {
        get => _header;
        set
        {
            _header = value;
            _name.Text = Loc.T(value);
            AutomationProperties.SetName(_slider, _name.Text);
        }
    }

    public double From { get; set; }
    public double To { get; set; } = 1;
    public double Step { get; set; } = 0.01;

    /// <summary>Number format.</summary>
    public string Format { get; set; } = "0.##";

    /// <summary>Shown instead of the number.</summary>
    public string? Words
    {
        get => _words;
        set
        {
            _words = value;
            _value.Style = Ui.Style(value == null ? "NumberStyle" : "ValueStyle");

            if (value != null)
            {
                _value.Text = Loc.T(value);
            }
        }
    }

    public Setting<double>? Setting
    {
        get => _setting;
        set
        {
            _setting = value;
            if (value != null && IsLoaded)
            {
                Bind(value);
            }
        }
    }

    private void Bind(Setting<double> setting)
    {
        _isBound = true;
        // A minimum above the maximum would change the maximum too.
        _slider.Maximum = Math.Max(To, From);
        _slider.Minimum = From;
        _slider.StepFrequency = _slider.SmallChange = Step;
        Ui.Bind(setting, nameof(setting.Value), () =>
        {
            var now = setting.Value;
            if (_words == null)
            {
                _value.Text = now.ToString(Format);
            }

            if (_slider.Value != now)
            {
                _slider.Value = now;
            }
        });
        _slider.ValueChanged += (_, e) => setting.Value = e.NewValue;
    }
}

/// <summary>
/// Port number. Applied with Enter or when the focus is lost, so that nothing listens on an incomplete number.
/// </summary>
public sealed partial class PortRow : Row
{
    private readonly TextBox _box = new() { Width = 96, MaxLength = 5 };
    private Setting<int>? _setting;

    public PortRow()
    {
        Header = "common.Port";
        Control = _box;
        _box.LostFocus += (_, _) => CommitText();
        _box.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Enter)
            {
                CommitText();
            }
        };
    }

    public Setting<int>? Setting
    {
        get => _setting;
        set
        {
            _setting = value;
            if (value != null)
            {
                Ui.Bind(value, nameof(value.Value), Show);
            }
        }
    }

    private void CommitText()
    {
        if (_setting == null) return;

        _setting.Value = Ports.Read(_box.Text) ?? _setting.Value;
        // Restores the last valid port.
        Show();
    }

    private void Show() => _box.Text = $"{_setting!.Value}";
}

/// <summary>Row with a colour picker.</summary>
public sealed partial class ColorRow : Row
{
    private readonly SolidColorBrush _brush = new();
    private readonly ColorPicker _picker = new() { IsAlphaEnabled = false, IsMoreButtonVisible = true };
    private Setting<Rgb>? _setting;

    public ColorRow() => Control = new Button
    {
        Content = new Border { Width = 64, Height = 20, CornerRadius = new CornerRadius(4), Background = _brush },
        Flyout = new Flyout { Content = _picker },
    };

    public Setting<Rgb>? Setting
    {
        get => _setting;
        set
        {
            _setting = value;
            if (value == null) return;

            Ui.Bind(value, nameof(value.Value), () =>
            {
                var c = value.Value;
                _brush.Color = Windows.UI.Color.FromArgb(255, c.R, c.G, c.B);
                if (_picker.Color != _brush.Color)
                {
                    _picker.Color = _brush.Color;
                }
            });
            _picker.ColorChanged += (_, e) => value.Value = new Rgb(e.NewColor.R, e.NewColor.G, e.NewColor.B);
        }
    }
}
